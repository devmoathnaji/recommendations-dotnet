using Recommender.Api.Data;
using Recommender.Api.Ml;

namespace Recommender.Tests;

public class RecommendationTests
{
    private static readonly SampleData.Result Sample = SampleData.Generate();
    private static readonly RatingStore Store = new(Sample.Movies, Sample.Ratings);
    private static readonly RecommendationService Service = Trained(Store);

    private static RecommendationService Trained(RatingStore store)
    {
        var service = new RecommendationService(store);
        service.Retrain();
        return service;
    }

    [Fact]
    public void The_model_guesses_hidden_ratings_much_better_than_always_guessing_the_average()
    {
        var average = Sample.Ratings.Average(r => r.Score);
        var baseline = Math.Sqrt(Sample.Ratings.Average(r => Math.Pow(r.Score - average, 2)));

        // Always guessing the average is wrong by about one star. The model must cut that mistake by a third or more.
        Assert.True(Service.Model!.TestError < baseline * 0.67,
            $"Model error {Service.Model.TestError:F2}, baseline error {baseline:F2}.");
    }

    [Fact]
    public void Recommendations_match_the_taste_the_user_was_generated_with()
    {
        // The model never saw the tastes, only the ratings. Across the first 50 users,
        // at least 4 of every 5 top recommendations should come from a genre the user loves.
        var hits = 0;
        var total = 0;
        for (var userId = 1; userId <= 50; userId++)
        {
            var loves = Sample.Tastes[userId].Loves;
            var top = Service.Recommend(userId, 5);
            Assert.Equal("personal", top.Source);
            hits += top.Items.Count(item => loves.Contains(item.Genre));
            total += top.Items.Count;
        }

        Assert.True(hits >= total * 0.8, $"Only {hits} of {total} recommendations matched the user's taste.");
    }

    [Fact]
    public void A_disliked_genre_almost_never_reaches_the_top_five()
    {
        var disliked = 0;
        for (var userId = 1; userId <= 100; userId++)
        {
            var dislikes = Sample.Tastes[userId].Dislikes;
            disliked += Service.Recommend(userId, 5).Items.Count(item => item.Genre == dislikes);
        }

        // 500 recommendations in total. No model is perfect, but more than 1% misses would be a real problem.
        Assert.InRange(disliked, 0, 5);
    }

    [Fact]
    public void Movies_the_user_already_rated_are_not_recommended()
    {
        var seen = Store.ForUser(1).Select(r => r.MovieId).ToHashSet();
        var all = Service.Recommend(1, 50);

        Assert.DoesNotContain(all.Items, item => seen.Contains(item.MovieId));
        Assert.Equal(Sample.Movies.Count - seen.Count, all.Items.Count);
    }

    [Fact]
    public void A_new_user_gets_the_popular_list()
    {
        var result = Service.Recommend(userId: 999_999, count: 5);

        Assert.Equal("popular", result.Source);
        Assert.Equal(5, result.Items.Count);
    }

    [Fact]
    public void A_new_user_gets_personal_results_after_rating_and_retraining()
    {
        var store = new RatingStore(Sample.Movies, Sample.Ratings);
        var service = Trained(store);
        const int newUser = 5000;

        // The new user loves Sci-Fi and dislikes Comedy.
        foreach (var movie in Sample.Movies.Where(m => m.Genre == "Sci-Fi").Take(5))
            store.Save(new Rating(newUser, movie.Id, 5f));
        foreach (var movie in Sample.Movies.Where(m => m.Genre == "Comedy").Take(3))
            store.Save(new Rating(newUser, movie.Id, 1f));

        Assert.Equal("popular", service.Recommend(newUser, 3).Source);

        service.Retrain();
        var top = service.Recommend(newUser, 3);

        Assert.Equal("personal", top.Source);
        Assert.All(top.Items, item => Assert.Equal("Sci-Fi", item.Genre));
    }

    [Fact]
    public void Saving_a_rating_twice_keeps_only_the_latest()
    {
        var store = new RatingStore(Sample.Movies, []);
        store.Save(new Rating(1, 1, 2f));
        store.Save(new Rating(1, 1, 4.5f));

        var rating = Assert.Single(store.ForUser(1));
        Assert.Equal(4.5f, rating.Score);
    }
}
