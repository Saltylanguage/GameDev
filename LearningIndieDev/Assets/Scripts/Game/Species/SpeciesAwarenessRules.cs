using System;

namespace SaltyGame
{
    public sealed class SpeciesAwarenessRules
    {
        public static SpeciesAwarenessRules None { get; } = new SpeciesAwarenessRules();

        readonly GridPattern visionPattern;
        readonly GridPattern predatorDetectionPattern;

        public SpeciesAwarenessRules(int visionRange = 0, int intelligence = 0, int predatorDetectionRangeBonus = 0,
            float camouflageChance = 0f)
        {
            if (visionRange < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(visionRange), visionRange, "Vision range cannot be negative.");
            }

            if (intelligence < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(intelligence), intelligence, "Intelligence cannot be negative.");
            }

            if (predatorDetectionRangeBonus < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(predatorDetectionRangeBonus), predatorDetectionRangeBonus, "Predator detection range cannot be negative.");
            }

            VisionRange = visionRange;
            Intelligence = intelligence;
            PredatorDetectionRangeBonus = predatorDetectionRangeBonus;
            CamouflageChance = Math.Clamp(camouflageChance, 0f, 1f);
            visionPattern = GridPatternTemplates.CreateMooreRange(visionRange);
            predatorDetectionPattern = GridPatternTemplates.CreateMooreRange(visionRange + predatorDetectionRangeBonus);
        }

        public int VisionRange { get; }
        public int Intelligence { get; }
        public int PredatorDetectionRangeBonus { get; }
        public float CamouflageChance { get; }
        public GridPattern VisionPattern => visionPattern;
        public GridPattern PredatorDetectionPattern => predatorDetectionPattern;
    }
}
