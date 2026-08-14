using System;
using System.IO;
using System.Threading;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;

namespace Dugout.App
{
    /// <summary>
    /// Reading and writing career saves.
    ///
    /// Serialisation happens on the calling thread, but the file write is handed to a background
    /// thread: on Android, writing several megabytes to internal storage can stall for hundreds of
    /// milliseconds, and doing that on the main thread produces a visible hitch every time the
    /// manager advances a day.
    /// </summary>
    public sealed class SaveManager
    {
        public const string AutoSaveSlot = "autosave";

        private Thread _writer;
        private byte[] _pendingBytes;
        private string _pendingPath;
        private volatile bool _writing;

        /// <summary>True while a background write is still in flight.</summary>
        public bool IsWriting { get { return _writing; } }

        private static string DirectoryPath
        {
            get { return Path.Combine(Application.persistentDataPath, "careers"); }
        }

        public static string PathFor(string slot)
        {
            return Path.Combine(DirectoryPath, slot + ".dgt");
        }

        public bool Exists(string slot)
        {
            return File.Exists(PathFor(slot));
        }

        public byte[] LoadBytes(string slot)
        {
            string path = PathFor(slot);
            if (!File.Exists(path)) return null;

            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not read save '" + slot + "': " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// Serialises now and writes in the background. Serialisation must stay on the main thread
        /// because it walks the live world; only the file I/O is safe to move off it.
        /// </summary>
        public void SaveAsync(string slot, WorldDatabase world, CareerState career,
            RelationshipSystem relationships)
        {
            if (world == null) return;

            // A save already in flight is left to finish; skipping is better than queueing, since
            // the next autosave will capture the same state a moment later anyway.
            if (_writing) return;

            byte[] bytes;
            try
            {
                bytes = WorldSerializer.Save(world, career, relationships);
            }
            catch (Exception e)
            {
                Debug.LogError("Failed to serialise career: " + e);
                return;
            }

            _pendingBytes = bytes;
            _pendingPath = PathFor(slot);
            _writing = true;

            _writer = new Thread(WriteWorker);
            _writer.IsBackground = true;
            _writer.Start();
        }

        private void WriteWorker()
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);

                // Write to a temporary file first, then move it into place. A save interrupted by
                // Android killing the process then leaves the previous save intact rather than a
                // truncated file that will not load.
                string temporary = _pendingPath + ".tmp";
                File.WriteAllBytes(temporary, _pendingBytes);

                if (File.Exists(_pendingPath)) File.Delete(_pendingPath);
                File.Move(temporary, _pendingPath);
            }
            catch (Exception e)
            {
                Debug.LogError("Failed to write career save: " + e);
            }
            finally
            {
                _pendingBytes = null;
                _writing = false;
            }
        }

        /// <summary>Blocks until any in-flight write finishes. Used on quit.</summary>
        public void Flush(int timeoutMilliseconds)
        {
            if (_writer == null || !_writer.IsAlive) return;
            _writer.Join(timeoutMilliseconds);
        }

        public void Delete(string slot)
        {
            string path = PathFor(slot);
            if (File.Exists(path)) File.Delete(path);
        }

        public long SizeOf(string slot)
        {
            string path = PathFor(slot);
            if (!File.Exists(path)) return 0;
            return new FileInfo(path).Length;
        }
    }
}
