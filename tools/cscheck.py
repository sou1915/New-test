#!/usr/bin/env python3
"""
A structural consistency checker for the C# sources in this repository.

This is NOT a compiler. It exists because the project is built in an environment where no C#
toolchain is reachable, and it catches the class of mistakes that are otherwise invisible until
the project is first opened in Unity:

  * unbalanced braces / parentheses / brackets in a file
  * two members declared in one type with the same name and the same parameter types
  * a static member access `Type.Member` where `Type` is one of ours but `Member` is not declared
  * assembly-boundary violations (an engine-free assembly touching UnityEngine, or a lower layer
    reaching up into a higher one)

Run: python3 tools/cscheck.py [--quiet]
Exit code is non-zero when an error (not a warning) is found.
"""

import os
import re
import sys
from collections import defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SCRIPTS = os.path.join(ROOT, "Assets")

PURE_ASSEMBLY_DIRS = [
    os.path.join("Assets", "Scripts", "Core"),
    os.path.join("Assets", "Scripts", "Data"),
    os.path.join("Assets", "Scripts", "Simulation"),
]

LAYER_ORDER = ["Core", "Data", "Simulation", "Presentation", "UI", "App", "Editor", "Tests"]
ALLOWED = {
    "Core": {"Core"},
    "Data": {"Core", "Data"},
    "Simulation": {"Core", "Data", "Simulation"},
    "Presentation": {"Core", "Data", "Simulation", "Presentation"},
    "UI": {"Core", "Data", "Simulation", "Presentation", "UI"},
    "App": set(LAYER_ORDER),
    "Editor": set(LAYER_ORDER),
    "Tests": set(LAYER_ORDER),
}

errors = []
warnings = []


def strip_code(text):
    """
    Replace comments, string literals and character literals with equivalent-length blanks,
    preserving newlines so reported line numbers stay accurate.

    Written as an explicit scanner rather than a set of regexes: an apostrophe inside a doc
    comment ("the club's finances") makes a naive char-literal regex swallow everything up to the
    next apostrophe, which silently eats braces and produces nonsense balance errors.
    """
    out = []
    i = 0
    n = len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""

        if c == "/" and nxt == "/":
            while i < n and text[i] != "\n":
                out.append(" ")
                i += 1
            continue

        if c == "/" and nxt == "*":
            while i < n and not (text[i] == "*" and i + 1 < n and text[i + 1] == "/"):
                out.append("\n" if text[i] == "\n" else " ")
                i += 1
            out.append("  ")
            i += 2
            continue

        if c == "@" and nxt == '"':
            out.append("  ")
            i += 2
            while i < n:
                if text[i] == '"':
                    if i + 1 < n and text[i + 1] == '"':
                        out.append("  ")
                        i += 2
                        continue
                    out.append(" ")
                    i += 1
                    break
                out.append("\n" if text[i] == "\n" else " ")
                i += 1
            continue

        if c == '"':
            out.append(" ")
            i += 1
            while i < n:
                if text[i] == "\\":
                    out.append("  ")
                    i += 2
                    continue
                if text[i] == '"':
                    out.append(" ")
                    i += 1
                    break
                out.append("\n" if text[i] == "\n" else " ")
                i += 1
            continue

        if c == "'":
            out.append(" ")
            i += 1
            while i < n:
                if text[i] == "\\":
                    out.append("  ")
                    i += 2
                    continue
                if text[i] == "'":
                    out.append(" ")
                    i += 1
                    break
                out.append("\n" if text[i] == "\n" else " ")
                i += 1
            continue

        out.append(c)
        i += 1

    return "".join(out)


TYPE_DECL_RE = re.compile(
    r"\b(?:public|internal|private|protected)\s+"
    r"(?:(?:static|sealed|abstract|partial|readonly|ref|unsafe|new)\s+)*"
    r"(class|struct|enum|interface)\s+([A-Za-z_]\w*)\s*(<[^>{(]*>)?"
)


def layer_of(path):
    rel = os.path.relpath(path, ROOT)
    parts = rel.split(os.sep)
    if "Tests" in parts:
        return "Tests"
    if parts[:2] == ["Assets", "Editor"]:
        return "Editor"
    if len(parts) >= 3 and parts[0] == "Assets" and parts[1] == "Scripts":
        return parts[2]
    return None


def collect_files():
    out = []
    for base, _dirs, files in os.walk(SCRIPTS):
        for f in files:
            if f.endswith(".cs"):
                out.append(os.path.join(base, f))
    return sorted(out)


def line_of(code, pos):
    return code.count("\n", 0, pos) + 1


def check_balance(path, code):
    for open_ch, close_ch, label in (("{", "}", "braces"), ("(", ")", "parentheses"),
                                     ("[", "]", "brackets")):
        depth = 0
        for idx, ch in enumerate(code):
            if ch == open_ch:
                depth += 1
            elif ch == close_ch:
                depth -= 1
                if depth < 0:
                    errors.append("%s: unbalanced %s (extra '%s' at line %d)"
                                  % (rel(path), label, close_ch, line_of(code, idx)))
                    break
        if depth > 0:
            errors.append("%s: unbalanced %s (%d unclosed '%s')"
                          % (rel(path), label, depth, open_ch))


def rel(path):
    return os.path.relpath(path, ROOT)


def extract_body(code, start):
    i = code.find("{", start)
    if i < 0:
        return ""
    depth = 0
    for j in range(i, len(code)):
        if code[j] == "{":
            depth += 1
        elif code[j] == "}":
            depth -= 1
            if depth == 0:
                return code[i + 1:j]
    return code[i + 1:]


def parse_types(files, sources):
    types = {}
    for path in files:
        code = sources[path]
        for m in TYPE_DECL_RE.finditer(code):
            kind, name, generics = m.group(1), m.group(2), m.group(3)
            arity = 0 if not generics else generics.count(",") + 1
            key = name if arity == 0 else "%s`%d" % (name, arity)
            if key in types:
                warnings.append("%s: type '%s' also declared in %s"
                                % (rel(path), key, rel(types[key]["file"])))
                continue
            types[key] = {
                "kind": kind,
                "name": name,
                "arity": arity,
                "file": path,
                "layer": layer_of(path),
                "members": set(),
                "body": extract_body(code, m.end()),
            }
    return types


MEMBER_RE = re.compile(
    r"\b(?:public|internal|protected|private)\s+"
    r"(?:(?:static|readonly|const|sealed|override|virtual|abstract|extern|unsafe|new|partial|async|volatile|implicit|explicit)\s+)*"
    r"(?:[A-Za-z_][\w<>,\.\[\]\?]*\s+)?"
    r"([A-Za-z_]\w*)\s*(?=[\(\{=;,])"
)

ENUM_MEMBER_RE = re.compile(r"^\s*([A-Za-z_]\w*)\s*(?:=|,|$)", re.M)

METHOD_RE = re.compile(
    r"\b(?:public|internal|protected|private)\s+"
    r"(?:(?:static|readonly|sealed|override|virtual|abstract|extern|unsafe|new|partial|async)\s+)*"
    r"([A-Za-z_][\w<>,\.\[\]\?]*)\s+([A-Za-z_]\w*)\s*\(([^)]*)\)"
)


def normalise_params(args):
    """Reduce a parameter list to a comparable tuple of types, ignoring names and modifiers."""
    args = args.strip()
    if not args:
        return ()
    out = []
    depth = 0
    current = ""
    for ch in args:
        if ch in "<[(":
            depth += 1
        elif ch in ">])":
            depth -= 1
        if ch == "," and depth == 0:
            out.append(current)
            current = ""
        else:
            current += ch
    out.append(current)

    result = []
    for piece in out:
        tokens = piece.replace("this ", "").strip().split()
        tokens = [t for t in tokens if t not in ("ref", "out", "in", "params")]
        if len(tokens) >= 2:
            result.append(tokens[-2])
        elif tokens:
            result.append(tokens[0])
    return tuple(result)


def collect_members(types):
    for info in types.values():
        body = info["body"]
        if info["kind"] == "enum":
            for m in ENUM_MEMBER_RE.finditer(body):
                info["members"].add(m.group(1))
            continue
        for m in MEMBER_RE.finditer(body):
            info["members"].add(m.group(1))
        for m in TYPE_DECL_RE.finditer(body):
            info["members"].add(m.group(2))


def check_duplicate_members(types):
    for key, info in types.items():
        if info["kind"] == "enum":
            continue
        seen = defaultdict(int)
        for m in METHOD_RE.finditer(info["body"]):
            member, args = m.group(2), m.group(3)
            seen[(member, normalise_params(args))] += 1
        for (member, params), count in seen.items():
            if count > 1:
                errors.append("%s: '%s.%s(%s)' declared %d times"
                              % (rel(info["file"]), info["name"], member,
                                 ", ".join(params), count))


STATIC_ACCESS_RE = re.compile(r"(?<![\w.])([A-Z]\w*)\.([A-Za-z_]\w*)")


def check_static_access(files, sources, types):
    by_name = {}
    for key, info in types.items():
        by_name.setdefault(info["name"], info)

    for path in files:
        code = sources[path]
        layer = layer_of(path)

        # Identifiers declared as locals in this file could shadow a type name.
        locals_here = set()
        for m in re.finditer(r"\b(?:var|[A-Za-z_][\w<>,\.\[\]\?]*)\s+([a-z]\w*)\s*[=;,)]", code):
            locals_here.add(m.group(1))

        for m in STATIC_ACCESS_RE.finditer(code):
            owner, member = m.group(1), m.group(2)
            info = by_name.get(owner)
            if info is None or owner in locals_here:
                continue
            if info["arity"] != 0:
                continue
            if member not in info["members"]:
                bucket = errors if info["kind"] == "enum" else warnings
                bucket.append("%s:%d '%s.%s' not declared on %s (%s)"
                              % (rel(path), line_of(code, m.start()), owner, member,
                                 owner, rel(info["file"])))

            if layer in ALLOWED:
                other_layer = info["layer"]
                if other_layer and other_layer not in ALLOWED[layer]:
                    errors.append("%s:%d (%s layer) uses '%s' from the %s layer"
                                  % (rel(path), line_of(code, m.start()), layer, owner, other_layer))


# Types from the BCL and Unity that we legitimately reference but do not declare.
KNOWN_EXTERNAL = {
    # BCL
    "System", "Object", "String", "Int32", "Single", "Boolean", "Byte", "SByte", "Int16",
    "UInt16", "UInt32", "Int64", "UInt64", "Double", "Decimal", "Char", "Array", "Math",
    "Convert", "Buffer", "BitConverter", "Encoding", "StringComparer", "StringComparison",
    "StringBuilder", "List", "Dictionary", "HashSet", "Stack", "Queue", "IList", "ICollection",
    "IEnumerable", "IEnumerator", "IComparer", "IComparable", "IEquatable", "IDisposable",
    "KeyValuePair", "Comparison", "Action", "Func", "Predicate", "Nullable", "Span", "ReadOnlySpan",
    "Exception", "InvalidOperationException", "ArgumentException", "ArgumentNullException",
    "NotSupportedException", "IndexOutOfRangeException", "Environment", "DateTime", "TimeSpan",
    "Guid", "Random", "Task", "Thread", "CultureInfo", "MidpointRounding", "Path", "File",
    "Directory", "FileStream", "MemoryStream", "Stream", "GC", "Interlocked", "Monitor",
    "FileInfo", "DirectoryInfo", "StreamReader", "StreamWriter", "BinaryReader", "BinaryWriter",
    "CancellationToken", "Stopwatch", "Tuple", "ValueTuple", "Enum", "Type", "Attribute",
    "Flags", "Serializable", "MethodImpl", "MethodImplOptions", "IFormatProvider",
    # Unity
    "UnityEngine", "UnityEditor", "MonoBehaviour", "ScriptableObject", "GameObject", "Transform",
    "Vector2", "Vector3", "Vector4", "Quaternion", "Color", "Color32", "Mathf", "Time", "Debug",
    "Camera", "Mesh", "Material", "Shader", "Texture2D", "Renderer", "MeshRenderer", "MeshFilter",
    "Application", "Screen", "QualitySettings", "Resources", "SceneManager", "Coroutine",
    "WaitForSeconds", "WaitForEndOfFrame", "AudioSource", "AudioClip", "AnimationCurve",
    "Rect", "RectTransform", "Bounds", "Gradient", "Light", "LightType", "Input", "Touch",
    "TouchPhase", "SystemInfo", "PlayerPrefs", "Random", "Physics", "RaycastHit", "Ray",
    "LayerMask", "Space", "SpaceType", "Vector2Int", "Vector3Int", "Matrix4x4", "Graphics",
    "MaterialPropertyBlock", "GPUInstancing", "CombineInstance", "BoneWeight", "Keyframe",
    "TextAsset", "Sprite", "RenderTexture", "CameraClearFlags", "FilterMode", "TextureFormat",
    "TextureWrapMode", "ShadowCastingMode", "LightShadows", "AmbientMode", "FogMode",
    "RenderSettings", "AudioListener", "AudioRolloffMode", "AudioSettings", "Handheld",
    "SystemLanguage", "RuntimePlatform", "HideFlags", "Object", "ScriptableObjectType",
    # UI Toolkit
    "VisualElement", "UIDocument", "PanelSettings", "Label", "Button", "ScrollView", "TextField",
    "Slider", "SliderInt", "Toggle", "DropdownField", "ListView", "Length", "StyleLength",
    "StyleColor", "StyleFloat", "StyleEnum", "DisplayStyle", "FlexDirection", "Align", "Justify",
    "Position", "Wrap", "Overflow", "TextAnchor", "FontStyle", "Font", "PickingMode",
    "PointerDownEvent", "PointerUpEvent", "PointerMoveEvent", "ClickEvent", "GeometryChangedEvent",
    "EventBase", "EventCallback", "IStyle", "StyleKeyword", "TextOverflow", "WhiteSpace",
    "VisualTreeAsset", "StyleSheet", "ThemeStyleSheet", "PanelScaleMode", "PanelScreenMatchMode",
    "TextElement", "BaseField", "INotifyValueChanged", "ChangeEvent", "Image", "ScaleMode",
    # Test framework
    "Test", "TestFixture", "SetUp", "TearDown", "Assert", "Is", "Has", "Throws", "TestCase",
    "NUnit", "Category", "Description",
    # Editor
    "BuildPipeline", "BuildPlayerOptions", "BuildTarget", "BuildTargetGroup", "BuildOptions",
    "BuildReport", "BuildResult", "EditorUserBuildSettings", "PlayerSettings", "EditorApplication",
    "AssetDatabase", "MenuItem", "EditorBuildSettings", "EditorBuildSettingsScene", "EditorUtility",
    "ScriptingImplementation", "AndroidArchitecture", "AndroidSdkVersions", "ApiCompatibilityLevel",
    "ManagedStrippingLevel", "MobileTextureSubtarget", "AndroidBuildType", "NamedBuildTarget",
    "UIOrientation", "AndroidBuildSystem",
}

NEW_TYPE_RE = re.compile(r"\bnew\s+([A-Z]\w*)\s*[\(\[<{]")


def check_unknown_types(files, sources, types):
    known_names = {info["name"] for info in types.values()}
    for path in files:
        code = sources[path]
        for m in NEW_TYPE_RE.finditer(code):
            name = m.group(1)
            if name in known_names or name in KNOWN_EXTERNAL:
                continue
            # Generic type parameters (T, TKey, TValue, K, V) are not concrete types.
            if len(name) == 1 or re.match(r"^T[A-Z]\w*$", name):
                continue
            errors.append("%s:%d instantiates unknown type '%s'"
                          % (rel(path), line_of(code, m.start()), name))



CSHARP_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class",
    "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event",
    "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if",
    "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace", "new",
    "null", "object", "operator", "out", "override", "params", "private", "protected", "public",
    "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static",
    "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong",
    "unchecked", "unsafe", "ushort", "using", "var", "virtual", "void", "volatile", "while",
    "value", "nameof", "when", "where", "yield", "get", "set", "add", "remove", "async", "await",
    "partial", "global", "dynamic", "from", "select", "orderby",
}

STATIC_METHOD_RE = re.compile(
    r"\b(?:public|internal|protected|private)\s+static\s+"
    r"(?:(?:readonly|extern|unsafe|new|partial|async)\s+)*"
    r"(?:[A-Za-z_][\w<>,\.\[\]\?]*)\s+([A-Za-z_]\w*)\s*\(([^)]*)\)\s*(?=\{)"
)


def declared_names_in(body):
    """Locals, parameters of lambdas, foreach variables and out-vars declared inside a body."""
    names = set()

    # `Type name = ...`, `Type name;`, `Type name)` etc.
    for m in re.finditer(r"\b[A-Za-z_][\w<>,\.\[\]\?]*\s+([a-z_]\w*)\s*(?==[^=]|;|\)|,|\bin\b)", body):
        names.add(m.group(1))
    # `out Type name`
    for m in re.finditer(r"\bout\s+[A-Za-z_][\w<>\.\[\]\?]*\s+([a-z_]\w*)", body):
        names.add(m.group(1))
    # lambda parameters: `x =>` and `(a, b) =>`
    for m in re.finditer(r"\(?\s*([a-z_]\w*)\s*\)?\s*=>", body):
        names.add(m.group(1))
    for m in re.finditer(r"\(([^)]*)\)\s*=>", body):
        for piece in m.group(1).split(","):
            token = re.sub(r"[^\w]", "", piece.strip().split(" ")[-1])
            if re.match(r"^[a-z_]\w*$", token):
                names.add(token)
    # `foreach (Type name in ...)`
    for m in re.finditer(r"\bforeach\s*\(\s*[A-Za-z_][\w<>,\.\[\]\?]*\s+([a-z_]\w*)\s+in\b", body):
        names.add(m.group(1))
    return names


def check_static_method_scope(files, sources, types):
    """
    Flags identifiers used inside a static method that are not parameters, locals, or members of
    the enclosing type. Static methods cannot see instance state, which makes the scope closed
    enough to check without a full symbol table — and this is precisely the mistake of pasting a
    call into a method whose signature lacks the arguments it needs.
    """
    known_type_names = {info["name"] for info in types.values()}

    for key, info in types.items():
        body = info["body"]
        members = info["members"]

        for m in STATIC_METHOD_RE.finditer(body):
            method_name = m.group(1)
            params = m.group(2)
            method_body = extract_body(body, m.end() - 1)
            if not method_body:
                continue

            allowed = set(members) | CSHARP_KEYWORDS | known_type_names | KNOWN_EXTERNAL
            allowed |= declared_names_in(method_body)

            for piece in params.split(","):
                declaration = piece.split("=")[0]
                tokens = declaration.replace("this ", "").strip().split()
                if tokens:
                    allowed.add(tokens[-1])

            # Only lowercase identifiers not preceded by a dot: locals and parameters by convention.
            for use in re.finditer(r"(?<![\w.])([a-z_]\w*)\s*(?![\w(]|\s*=>)", method_body):
                name = use.group(1)
                if name in allowed:
                    continue
                errors.append("%s: '%s.%s' uses undeclared identifier '%s'"
                              % (rel(info["file"]), info["name"], method_name, name))
                break


def check_engine_purity(files, sources):
    for path in files:
        r = rel(path)
        if not any(r.startswith(d) for d in PURE_ASSEMBLY_DIRS):
            continue
        code = sources[path]
        for bad in ("UnityEngine", "UnityEditor"):
            if re.search(r"\b%s\b" % bad, code):
                errors.append("%s: engine-free assembly must not reference %s" % (r, bad))


def main():
    quiet = "--quiet" in sys.argv
    files = collect_files()
    if not files:
        print("no C# files found")
        return 1

    sources = {}
    for path in files:
        sources[path] = strip_code(open(path, encoding="utf-8").read())

    for path in files:
        check_balance(path, sources[path])

    types = parse_types(files, sources)
    collect_members(types)
    check_duplicate_members(types)
    check_static_access(files, sources, types)
    check_unknown_types(files, sources, types)
    check_static_method_scope(files, sources, types)
    check_engine_purity(files, sources)

    print("checked %d files, %d types" % (len(files), len(types)))
    if not quiet:
        for w in warnings:
            print("WARN  " + w)
    for e in errors:
        print("ERROR " + e)
    print("%d error(s), %d warning(s)" % (len(errors), len(warnings)))
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
