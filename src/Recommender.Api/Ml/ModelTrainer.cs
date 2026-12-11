using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using Recommender.Api.Data;

namespace Recommender.Api.Ml;

/// <summary>The row format ML.NET reads while training and scoring.</summary>
public class RatingRow
{
    public int UserId { get; set; }
    public int MovieId { get; set; }
    public float Label { get; set; }
}

public class ScoredRow
{
    public int MovieId { get; set; }
    public float Score { get; set; }
}

/// <summary>A trained model, with the facts we need to use it safely.</summary>
public record TrainedModel(
    MLContext Context,
    ITransformer Transformer,
    IReadOnlySet<int> KnownUsers,
    IReadOnlySet<int> KnownMovies,
    int RatingCount,
    double TestError,
    DateTime TrainedAtUtc);

public static class ModelTrainer
{
    /// <summary>
    /// Learns from the ratings with matrix factorization.
    ///
    /// Picture a table: one row per user, one column per movie, a score where the user rated the movie.
    /// Most cells are empty. Training learns a short list of numbers for every user and every movie,
    /// so that "user numbers x movie numbers" comes close to the scores we do know.
    /// After that, the same multiplication gives a guess for every empty cell.
    /// </summary>
    public static TrainedModel Train(IReadOnlyList<Rating> ratings, int seed = 1)
    {
        var context = new MLContext(seed);
        var rows = ratings.Select(r => new RatingRow { UserId = r.UserId, MovieId = r.MovieId, Label = r.Score }).ToList();

        // 1. Measure. Hide 20% of the ratings, train on the rest, then see how well we guess the hidden ones.
        var split = context.Data.TrainTestSplit(context.Data.LoadFromEnumerable(rows), testFraction: 0.2, seed: seed);
        var testModel = Pipeline(context).Fit(split.TrainSet);
        var testError = RootMeanSquaredError(context, testModel, split.TestSet);

        // 2. Train the model we will really use, on all the ratings.
        var model = Pipeline(context).Fit(context.Data.LoadFromEnumerable(rows));

        return new TrainedModel(
            context,
            model,
            ratings.Select(r => r.UserId).ToHashSet(),
            ratings.Select(r => r.MovieId).ToHashSet(),
            ratings.Count,
            testError,
            DateTime.UtcNow);
    }

    private static IEstimator<ITransformer> Pipeline(MLContext context)
    {
        var options = new MatrixFactorizationTrainer.Options
        {
            MatrixColumnIndexColumnName = "UserKey",
            MatrixRowIndexColumnName = "MovieKey",
            LabelColumnName = nameof(RatingRow.Label),
            ApproximationRank = 16,      // how many hidden numbers each user and each movie gets
            NumberOfIterations = 200,    // how many times training goes over the ratings
            LearningRate = 0.1,          // how big each correction step is
            Lambda = 0.1,                // keeps the numbers small, so the model does not just memorize
            NumberOfThreads = 1,         // one thread gives the same result on every run
            Quiet = true,
        };

        // The trainer needs users and movies as positions (1st user, 2nd user...), not as raw ids.
        return context.Transforms.Conversion.MapValueToKey("UserKey", nameof(RatingRow.UserId))
            .Append(context.Transforms.Conversion.MapValueToKey("MovieKey", nameof(RatingRow.MovieId)))
            .Append(context.Recommendation().Trainers.MatrixFactorization(options));
    }

    /// <summary>
    /// The usual size of our mistake, in rating points. 0.5 means "wrong by about half a star".
    /// A user or movie that was only in the hidden 20% has no numbers yet, so it gives no score and is skipped.
    /// </summary>
    private static double RootMeanSquaredError(MLContext context, ITransformer model, IDataView test)
    {
        var scored = model.Transform(test);
        var labels = scored.GetColumn<float>(nameof(RatingRow.Label));
        var scores = scored.GetColumn<float>("Score");
        var errors = labels.Zip(scores)
            .Where(pair => !float.IsNaN(pair.Second))
            .Select(pair => Math.Pow(pair.First - pair.Second, 2))
            .ToList();
        return errors.Count == 0 ? double.NaN : Math.Sqrt(errors.Average());
    }
}
