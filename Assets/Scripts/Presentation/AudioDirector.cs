using Dugout.Core;
using Dugout.Simulation;
using UnityEngine;

namespace Dugout.Presentation
{
    /// <summary>
    /// Match audio, generated rather than sampled.
    ///
    /// Every sound here is synthesised into an AudioClip at startup — crowd noise is filtered
    /// noise, the whistle is a pair of detuned tones, a kick is a short noise burst. That keeps the
    /// APK free of audio assets entirely, and a few hundred kilobytes of generated PCM is far
    /// cheaper than a compressed crowd loop that has to be decoded continuously on a phone.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private AudioSource _ambience;
        private AudioSource _effects;
        private AudioSource _reaction;

        private AudioClip _crowdLoop;
        private AudioClip _whistle;
        private AudioClip _kick;
        private AudioClip _tackle;
        private AudioClip _cheer;
        private AudioClip _groan;

        private float _excitement;
        private float _targetExcitement;

        public float MasterVolume = 1f;
        public bool Muted;

        private const int SampleRate = 22050;

        public static AudioDirector Create(Transform parent)
        {
            GameObject go = new GameObject("AudioDirector");
            go.transform.SetParent(parent, false);

            AudioDirector director = go.AddComponent<AudioDirector>();
            director.BuildClips();
            director.BuildSources();
            return director;
        }

        private void BuildSources()
        {
            _ambience = gameObject.AddComponent<AudioSource>();
            _ambience.clip = _crowdLoop;
            _ambience.loop = true;
            _ambience.volume = 0.25f;
            _ambience.spatialBlend = 0f;
            _ambience.Play();

            _effects = gameObject.AddComponent<AudioSource>();
            _effects.spatialBlend = 0f;

            _reaction = gameObject.AddComponent<AudioSource>();
            _reaction.spatialBlend = 0f;
        }

        private void BuildClips()
        {
            _crowdLoop = BuildCrowdLoop(4f);
            _whistle = BuildWhistle(0.55f);
            _kick = BuildImpact(0.09f, 1600f, 0.55f);
            _tackle = BuildImpact(0.16f, 420f, 0.8f);
            _cheer = BuildCheer(2.2f, true);
            _groan = BuildCheer(1.6f, false);
        }

        /// <summary>
        /// Crowd noise: brown-ish noise with a slow amplitude wander. Looped seamlessly by
        /// cross-fading the tail into the head.
        /// </summary>
        private static AudioClip BuildCrowdLoop(float seconds)
        {
            int samples = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[samples];

            float running = 0f;
            System.Random rng = new System.Random(20260813);

            for (int i = 0; i < samples; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                running = running * 0.985f + white * 0.015f;

                float t = i / (float)SampleRate;
                float wander = 0.7f + 0.3f * Mathf.Sin(t * 0.7f) * Mathf.Sin(t * 0.23f);

                data[i] = running * 6f * wander;
            }

            // Cross-fade so the loop point is inaudible.
            int fade = Mathf.Min(samples / 8, SampleRate / 2);
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                data[i] = Mathf.Lerp(data[samples - fade + i], data[i], t);
            }

            return Make("CrowdLoop", data);
        }

        private static AudioClip BuildWhistle(float seconds)
        {
            int samples = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Min(1f, t * 40f) * Mathf.Exp(-t * 4.5f);

                // Two close tones plus a warble is what makes a whistle sound like a whistle.
                float warble = Mathf.Sin(t * Mathf.PI * 2f * 26f) * 55f;
                float tone = Mathf.Sin((3150f + warble) * t * Mathf.PI * 2f)
                             + 0.6f * Mathf.Sin((4180f + warble) * t * Mathf.PI * 2f);

                data[i] = tone * envelope * 0.32f;
            }

            return Make("Whistle", data);
        }

        private static AudioClip BuildImpact(float seconds, float centreFrequency, float noiseMix)
        {
            int samples = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[samples];
            System.Random rng = new System.Random((int)(centreFrequency));

            float previous = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Exp(-t * 45f);

                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                // One-pole low pass gives the noise a body rather than a hiss.
                previous = Mathf.Lerp(previous, noise, 0.35f);

                float tone = Mathf.Sin(centreFrequency * t * Mathf.PI * 2f);
                data[i] = (previous * noiseMix + tone * (1f - noiseMix)) * envelope * 0.55f;
            }

            return Make("Impact" + (int)centreFrequency, data);
        }

        private static AudioClip BuildCheer(float seconds, bool rising)
        {
            int samples = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[samples];
            System.Random rng = new System.Random(rising ? 7 : 13);

            float running = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / seconds / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                running = running * 0.97f + white * 0.03f;

                float envelope = rising
                    ? Mathf.Min(1f, t * 8f) * Mathf.Exp(-t * 1.6f)
                    : Mathf.Min(1f, t * 3f) * Mathf.Exp(-t * 2.4f);

                data[i] = running * 9f * envelope;
            }

            return Make(rising ? "Cheer" : "Groan", data);
        }

        private static AudioClip Make(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Crowd volume tracks how close the ball is to either goal, so the atmosphere rises and
        /// falls with the game rather than droning at one level.
        /// </summary>
        public void Tick(MatchEngine engine, float deltaTime)
        {
            float homeDistance = Vec2.Distance(engine.BallPos, engine.Home.AttackingGoal);
            float awayDistance = Vec2.Distance(engine.BallPos, engine.Away.AttackingGoal);
            float nearest = MathX.Min(homeDistance, awayDistance);

            _targetExcitement = MathX.Remap(nearest, 60f, 12f, 0f, 1f);
            _excitement = Mathf.Lerp(_excitement, _targetExcitement, 1f - Mathf.Exp(-2.5f * deltaTime));

            float volume = Muted ? 0f : (0.16f + _excitement * 0.34f) * MasterVolume;
            _ambience.volume = volume;
            _ambience.pitch = 0.94f + _excitement * 0.12f;
        }

        public void HandleEvent(MatchEvent e)
        {
            if (Muted) return;

            switch (e.Kind)
            {
                case MatchEventKind.Goal:
                    Play(_reaction, _cheer, 0.85f);
                    break;

                case MatchEventKind.Save:
                case MatchEventKind.Post:
                    Play(_reaction, _groan, 0.6f);
                    break;

                case MatchEventKind.Shot:
                case MatchEventKind.Pass:
                case MatchEventKind.LongPass:
                case MatchEventKind.Cross:
                case MatchEventKind.Clearance:
                    Play(_effects, _kick, 0.35f);
                    break;

                case MatchEventKind.Tackle:
                    Play(_effects, _tackle, 0.45f);
                    break;

                case MatchEventKind.Foul:
                case MatchEventKind.KickOff:
                case MatchEventKind.HalfTime:
                case MatchEventKind.FullTime:
                case MatchEventKind.Penalty:
                    Play(_effects, _whistle, 0.5f);
                    break;
            }
        }

        private void Play(AudioSource source, AudioClip clip, float volume)
        {
            if (clip == null || source == null) return;
            source.PlayOneShot(clip, volume * MasterVolume);
        }

        private void OnDestroy()
        {
            DestroyClip(_crowdLoop);
            DestroyClip(_whistle);
            DestroyClip(_kick);
            DestroyClip(_tackle);
            DestroyClip(_cheer);
            DestroyClip(_groan);
        }

        private static void DestroyClip(AudioClip clip)
        {
            if (clip != null) Destroy(clip);
        }
    }
}
