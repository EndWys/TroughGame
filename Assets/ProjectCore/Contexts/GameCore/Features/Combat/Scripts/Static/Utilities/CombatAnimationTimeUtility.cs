using System;

namespace ProjectCore.GameCore
{
    /// <summary>Deterministic mapping from simulation ticks to a normalized clip time, no Unity time involved.</summary>
    public static class CombatAnimationTimeUtility
    {
        /// <summary>Normalized time at the centre of the frame that matches the phase and its share of elapsed ticks.</summary>
        public static float EvaluateActionTime(ActionTimingData timing, float elapsedTicks, CombatAnimationClipData clip)
        {
            int total = timing.TotalTicks;
            if (total <= 0 || clip.TotalFrames <= 0) return 0f;
            if (float.IsNaN(elapsedTicks)) elapsedTicks = 0f;

            int tick = Math.Max(0, Math.Min((int)Math.Floor(elapsedTicks), total - 1));
            int start;
            int length;
            int firstFrame;
            int frames;
            if (tick < timing.PreparationTicks)
            {
                start = 0;
                length = timing.PreparationTicks;
                firstFrame = 0;
                frames = clip.PreparationFrames;
            }
            else if (tick < timing.ActiveEndTicks)
            {
                start = timing.PreparationTicks;
                length = timing.ActiveTicks;
                firstFrame = clip.PreparationFrames;
                frames = clip.ActiveFrames;
            }
            else
            {
                start = timing.ActiveEndTicks;
                length = timing.RecoveryTicks;
                firstFrame = clip.PreparationFrames + clip.ActiveFrames;
                frames = clip.RecoveryFrames;
            }

            // The clamp keeps a time before the start or past the end on the first or last frame of the phase.
            float fraction = Clamp01((elapsedTicks - start) / length);
            int frame = firstFrame + Math.Min(frames - 1, (int)Math.Floor(fraction * frames));
            return (frame + 0.5f) / clip.TotalFrames;
        }

        /// <summary>
        /// Normalized time at the centre of the frame of a clip whose frames are spread evenly over
        /// <paramref name="portion"/> of <paramref name="durationTicks"/>; the last frame is held afterwards.
        /// </summary>
        public static float EvaluateProgressTime(float elapsedTicks, int durationTicks, int frames, float portion)
        {
            if (durationTicks <= 0 || frames <= 0 || float.IsNaN(portion) || portion <= 0f || portion > 1f)
                throw new ArgumentException(CombatAnimationErrors.InvalidTimeInput);
            if (float.IsNaN(elapsedTicks)) elapsedTicks = 0f;

            float fraction = Clamp01(elapsedTicks / (durationTicks * portion));
            int frame = Math.Min(frames - 1, (int)Math.Floor(fraction * frames));
            return (frame + 0.5f) / frames;
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
