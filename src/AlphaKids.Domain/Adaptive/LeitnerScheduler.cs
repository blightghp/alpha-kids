using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Five-box Leitner spaced-repetition scheduler with session intervals [1, 2, 4, 8, 16].
/// </summary>
public static class LeitnerScheduler
{
    public static readonly int[] Intervals = [1, 2, 4, 8, 16];
    public const int MinBox = 1;
    public const int MaxBox = 5;

    public static string MakeKey(string skillId, string focus) =>
        $"{skillId}:{focus.Trim().ToUpperInvariant()}";

    public static int IntervalForBox(int box) =>
        Intervals[Math.Clamp(box, MinBox, MaxBox) - 1];

    /// <summary>
    /// Records an attempt on a spaced-repetition item.
    /// New items start at box 1; subsequent first-try correct answers promote box (+1 up to 5);
    /// any error resets to box 1.
    /// </summary>
    public static ReviewCard Record(ChildProfile profile, string skillId, string focus, bool firstTryCorrect)
    {
        ArgumentNullException.ThrowIfNull(profile);

        string normalizedFocus = focus.Trim().ToUpperInvariant();
        string key = MakeKey(skillId, normalizedFocus);

        if (!profile.ReviewCards.TryGetValue(key, out var card))
        {
            card = new ReviewCard
            {
                Item = normalizedFocus,
                SkillId = skillId,
                Box = MinBox,
                TimesSeen = 0,
            };
            profile.ReviewCards[key] = card;
        }

        bool alreadySeen = card.TimesSeen > 0;
        card.TimesSeen++;

        if (firstTryCorrect)
            card.Box = alreadySeen ? Math.Min(MaxBox, card.Box + 1) : MinBox;
        else
            card.Box = MinBox;

        card.DueSession = profile.SessionsCompleted + IntervalForBox(card.Box);
        return card;
    }

    /// <summary>
    /// Returns due cards (<see cref="ReviewCard.DueSession"/> &lt;= <see cref="ChildProfile.SessionsCompleted"/>),
    /// optionally scoped to <paramref name="worldId"/>, ordered by lowest box then earliest due session.
    /// </summary>
    public static IReadOnlyList<ReviewCard> GetDueCards(ChildProfile profile, int? worldId = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return profile.ReviewCards.Values
            .Where(c => c.DueSession <= profile.SessionsCompleted)
            .Where(c => worldId is null || Curriculum.Curriculum.TryGet(c.SkillId)?.WorldId == worldId.Value)
            .OrderBy(c => c.Box)
            .ThenBy(c => c.DueSession)
            .ToList();
    }
}
