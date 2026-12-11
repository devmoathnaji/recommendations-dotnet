namespace Recommender.Api.Data;

/// <summary>
/// Keeps the movies and ratings in memory. Enough for a proof of concept.
/// A real system reads these from a database or an event stream.
/// </summary>
public class RatingStore(IEnumerable<Movie> movies, IEnumerable<Rating> ratings)
{
    private readonly object _gate = new();
    private readonly List<Rating> _ratings = [.. ratings];

    public IReadOnlyDictionary<int, Movie> Movies { get; } = movies.ToDictionary(m => m.Id);

    public IReadOnlyList<Rating> All()
    {
        lock (_gate) return [.. _ratings];
    }

    public IReadOnlyList<Rating> ForUser(int userId)
    {
        lock (_gate) return [.. _ratings.Where(r => r.UserId == userId)];
    }

    /// <summary>Adds a rating, or replaces the user's earlier rating of the same movie.</summary>
    public void Save(Rating rating)
    {
        lock (_gate)
        {
            _ratings.RemoveAll(r => r.UserId == rating.UserId && r.MovieId == rating.MovieId);
            _ratings.Add(rating);
        }
    }
}
