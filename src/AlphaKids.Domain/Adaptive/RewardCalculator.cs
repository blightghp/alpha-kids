using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Effort-weighted, non-punitive star and sticker rewards (docs/GAME_DESIGN.md §6).
/// </summary>
public static class RewardCalculator
{
    /// <summary>1 star always; 2 stars if accuracy &gt;= 60 %; 3 stars if accuracy &gt;= 85 %.</summary>
    public static int CalculateStars(int totalExercises, int firstTryCorrect)
    {
        if (totalExercises <= 0)
            return 1;

        double accuracy = (double)Math.Max(0, firstTryCorrect) / totalExercises;
        if (accuracy >= 0.85)
            return 3;
        if (accuracy >= 0.60)
            return 2;
        return 1;
    }

    /// <summary>
    /// Awards 1 unowned sticker from <see cref="StickerCatalog.All"/> per completed session,
    /// plus 1 extra bonus sticker when the child levels up. Never awards duplicates.
    /// </summary>
    public static List<string> AwardStickers(ChildProfile profile, bool levelUp, IDomainRandom rng)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(rng);

        var owned = new HashSet<string>(profile.Stickers, StringComparer.OrdinalIgnoreCase);
        var available = StickerCatalog.All
            .Where(s => !owned.Contains(s.Key))
            .ToList();

        int count = levelUp ? 2 : 1;
        var awarded = new List<string>(count);

        for (int i = 0; i < count && available.Count > 0; i++)
        {
            int idx = rng.Next(0, available.Count);
            var sticker = available[idx];
            available.RemoveAt(idx);

            profile.Stickers.Add(sticker.Key);
            awarded.Add(sticker.Key);
        }

        return awarded;
    }
}
