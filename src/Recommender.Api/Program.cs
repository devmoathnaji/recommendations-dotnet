using Recommender.Api.Data;
using Recommender.Api.Ml;

var builder = WebApplication.CreateBuilder(args);

var sample = SampleData.Generate();
builder.Services.AddSingleton(new RatingStore(sample.Movies, sample.Ratings));
builder.Services.AddSingleton<RecommendationService>();
builder.Services.AddHostedService<RetrainJob>();

var app = builder.Build();

// Train once before taking requests, so the first visitor already gets personal results.
var first = app.Services.GetRequiredService<RecommendationService>().Retrain();
app.Logger.LogInformation("Model trained on {Count} ratings. Test error {Error:F3}.", first.RatingCount, first.TestError);

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/recommendations/{userId:int}", (int userId, int? count, RecommendationService recommendations) =>
    recommendations.Recommend(userId, Math.Clamp(count ?? 10, 1, 50)));

app.MapGet("/api/users/{userId:int}", (int userId, RatingStore store) =>
{
    var history = store.ForUser(userId)
        .OrderByDescending(r => r.Score)
        .Select(r => new { r.MovieId, store.Movies[r.MovieId].Title, store.Movies[r.MovieId].Genre, r.Score });

    // The hidden taste the sample user was generated with. The model never sees this; it is here so you can check the model.
    sample.Tastes.TryGetValue(userId, out var taste);
    return new { userId, generatedTaste = taste, history };
});

app.MapGet("/api/movies", (RatingStore store) => store.Movies.Values.OrderBy(m => m.Id));

app.MapPost("/api/ratings", (Rating rating, RatingStore store) =>
{
    if (rating.UserId <= 0) return Results.BadRequest(new { error = "userId must be a positive number." });
    if (!store.Movies.ContainsKey(rating.MovieId)) return Results.BadRequest(new { error = "Unknown movieId." });
    if (rating.Score is < 0.5f or > 5f) return Results.BadRequest(new { error = "score must be between 0.5 and 5." });

    store.Save(rating);
    return Results.Accepted(value: new { saved = rating, note = "The model uses this rating after the next retrain." });
});

app.MapPost("/api/model/retrain", (RecommendationService recommendations) => ModelInfo(recommendations.Retrain()));

app.MapGet("/api/model", (RecommendationService recommendations) =>
    recommendations.Model is { } model ? Results.Ok(ModelInfo(model)) : Results.NotFound());

app.Run();

static object ModelInfo(TrainedModel model) => new
{
    model.TrainedAtUtc,
    ratings = model.RatingCount,
    users = model.KnownUsers.Count,
    movies = model.KnownMovies.Count,
    testError = Math.Round(model.TestError, 3),
};
