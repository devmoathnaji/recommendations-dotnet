using Recommender.Api.Data;

namespace Recommender.Api.Ml;

public record Recommendation(int MovieId, string Title, string Genre, float Score);

/// <summary>"personal" = from the model. "popular" = the fallback when we know nothing about the user.</summary>
public record RecommendationList(int UserId, string Source, IReadOnlyList<Recommendation> Items);

public class RecommendationService(RatingStore store)
{
    private volatile TrainedModel? _model;

    public TrainedModel? Model => _model;

    /// <summary>Trains on the ratings we have now and starts using the new model. Requests in progress finish on the old one.</summary>
    public TrainedModel Retrain()
    {
        var model = ModelTrainer.Train(store.All());
        _model = model;
        return model;
    }

    public RecommendationList Recommend(int userId, int count)
    {
        var model = _model;
        var seen = store.ForUser(userId).Select(r => r.MovieId).ToHashSet();

        // Cold start: the model has no numbers for a user it never saw. Show what most people like.
        if (model is null || !model.KnownUsers.Contains(userId))
            return new RecommendationList(userId, "popular", Popular(seen, count));

        // Score only the movies the user has not seen yet.
        var candidates = store.Movies.Keys
            .Where(id => !seen.Contains(id) && model.KnownMovies.Contains(id))
            .Select(id => new RatingRow { UserId = userId, MovieId = id })
            .ToList();

        var scored = model.Transformer.Transform(model.Context.Data.LoadFromEnumerable(candidates));
        var items = model.Context.Data.CreateEnumerable<ScoredRow>(scored, reuseRowObject: false, ignoreMissingColumns: true)
            .Where(row => !float.IsNaN(row.Score))
            .OrderByDescending(row => row.Score)
            .Take(count)
            .Select(row => ToRecommendation(row.MovieId, Math.Clamp(row.Score, 0.5f, 5f)))
            .ToList();

        return new RecommendationList(userId, "personal", items);
    }

    /// <summary>
    /// Best average rating, with a correction: a movie with 3 perfect ratings should not beat
    /// a movie with 200 very good ones. So every movie starts with 10 "average" votes.
    /// </summary>
    private List<Recommendation> Popular(HashSet<int> seen, int count)
    {
        var all = store.All();
        if (all.Count == 0) return [];

        const int startingVotes = 10;
        var overallAverage = all.Average(r => r.Score);

        return all.GroupBy(r => r.MovieId)
            .Where(group => !seen.Contains(group.Key))
            .Select(group => (MovieId: group.Key,
                Score: (group.Sum(r => r.Score) + startingVotes * overallAverage) / (group.Count() + startingVotes)))
            .OrderByDescending(x => x.Score)
            .Take(count)
            .Select(x => ToRecommendation(x.MovieId, x.Score))
            .ToList();
    }

    private Recommendation ToRecommendation(int movieId, float score)
    {
        var movie = store.Movies[movieId];
        return new Recommendation(movie.Id, movie.Title, movie.Genre, MathF.Round(score, 2));
    }
}
