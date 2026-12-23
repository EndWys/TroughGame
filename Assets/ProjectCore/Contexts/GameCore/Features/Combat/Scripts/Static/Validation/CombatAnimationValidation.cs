using System;
using System.Collections.Generic;

namespace ProjectCore.GameCore
{
    public static class CombatAnimationValidation
    {
        public static void Validate(CombatAnimationConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config), CombatAnimationErrors.MissingConfig);

            Validate(config.ActionClips, config.HitFrames, config.DeathFrames, config.DeathClipPortion);
        }

        public static void Validate(
            IReadOnlyList<CombatAnimationClipData> clips, int hitFrames, int deathFrames, float deathClipPortion)
        {
            if (hitFrames < 1) throw new ArgumentException(CombatAnimationErrors.HitFramesMustBePositive);
            if (deathFrames < 1) throw new ArgumentException(CombatAnimationErrors.DeathFramesMustBePositive);
            if (float.IsNaN(deathClipPortion) || deathClipPortion <= 0f || deathClipPortion > 1f)
                throw new ArgumentException(CombatAnimationErrors.DeathPortionOutOfRange);

            if (clips == null) return;

            var actionIds = new HashSet<ushort>();
            var clipIndices = new HashSet<int>();
            for (int index = 0; index < clips.Count; index++)
            {
                CombatAnimationClipData clip = clips[index];
                if (clip.ActionId == 0) throw new ArgumentException(CombatAnimationErrors.ActionIdMustBeNonZero);
                if (!actionIds.Add(clip.ActionId))
                    throw new ArgumentException(CombatAnimationErrors.ActionIdMustBeUnique);
                if (clip.AnimatorClipIndex <= 0)
                    throw new ArgumentException(CombatAnimationErrors.ClipIndexMustBePositive);
                if (!clipIndices.Add(clip.AnimatorClipIndex))
                    throw new ArgumentException(CombatAnimationErrors.ClipIndexMustBeUnique);
                if (clip.PreparationFrames < 1 || clip.ActiveFrames < 1 || clip.RecoveryFrames < 1)
                    throw new ArgumentException(CombatAnimationErrors.PhaseNeedsFrames);
            }
        }
    }
}
