namespace Recommender.Api.Data;

/// <summary>
/// Builds a small, repeatable set of movies, users and ratings.
///
/// Every generated user has a hidden taste: two genres they love and one they dislike.
/// The recommender never sees that taste. It sees only the ratings.
/// So we can check its work: does it find the taste again from the ratings alone?
/// </summary>
public static class SampleData
{
    public static readonly string[] Genres = ["Action", "Comedy", "Drama", "Sci-Fi", "Horror", "Documentary"];

    private static readonly string[][] Titles =
    [
        ["Steel Horizon", "Last Convoy", "Redline Protocol", "Iron Harbor", "Zero Hour Run", "The Kestrel Job", "Burning Meridian", "Night Freight"],
        ["Accidentally Mayor", "Two Weddings and a Goat", "My Neighbor the Spy", "Office Hours", "The Wrong Suitcase", "Grandma Drives", "Plan C", "Mostly Harmless Cousins"],
        ["The Quiet Orchard", "Letters to Amman", "A Winter in June", "The Long Table", "Paper Boats", "What the River Kept", "Half a Promise", "The Tailor's Son"],
        ["Orbit Nine", "The Mars Ledger", "Signal from Kepler", "Clockwork Dawn", "The Last Algorithm", "Deep Field", "Colony Seven", "Echoes of Titan"],
        ["The Cellar Door", "Thirteen Steps Down", "Hollow Pines", "The Night Nurse", "Static", "Room 404", "The Borrowed Face", "Salt and Ashes"],
        ["Rivers of Sand", "The Bread Makers", "Inside the Data Center", "Wings over Petra", "The Chess Kids", "Deep Blue Reef", "Roads of Silk", "One Small Clinic"],
    ];

    public record Taste(string[] Loves, string Dislikes);

    public record Result(IReadOnlyList<Movie> Movies, IReadOnlyList<Rating> Ratings, IReadOnlyDictionary<int, Taste> Tastes);

    public static Result Generate(int users = 400, int ratingsPerUser = 14, int seed = 7)
    {
        var random = new Random(seed);

        var movies = new List<Movie>();
        for (var g = 0; g < Genres.Length; g++)
            foreach (var title in Titles[g])
                movies.Add(new Movie(movies.Count + 1, title, Genres[g]));

        // Some movies are simply better than others, whatever the genre.
        var quality = movies.ToDictionary(m => m.Id, _ => (float)(random.NextDouble() * 0.8 - 0.4));

        var ratings = new List<Rating>();
        var tastes = new Dictionary<int, Taste>();

        for (var userId = 1; userId <= users; userId++)
        {
            var shuffled = Genres.OrderBy(_ => random.Next()).ToArray();
            var taste = new Taste([shuffled[0], shuffled[1]], shuffled[2]);
            tastes[userId] = taste;

            var loved = movies.Where(m => taste.Loves.Contains(m.Genre)).ToList();
            var rated = new HashSet<int>();

            while (rated.Count < ratingsPerUser)
            {
                // People mostly watch what they like, so 60% of the picks come from the loved genres.
                var movie = random.NextDouble() < 0.6
                    ? loved[random.Next(loved.Count)]
                    : movies[random.Next(movies.Count)];
                if (!rated.Add(movie.Id)) continue;

                var baseScore = taste.Loves.Contains(movie.Genre) ? 4.4f
                    : movie.Genre == taste.Dislikes ? 1.6f
                    : 3.0f;
                var noise = (float)(random.NextDouble() - 0.5);
                var score = MathF.Round((baseScore + quality[movie.Id] + noise) * 2) / 2;
                ratings.Add(new Rating(userId, movie.Id, Math.Clamp(score, 0.5f, 5f)));
            }
        }

        return new Result(movies, ratings, tastes);
    }
}
