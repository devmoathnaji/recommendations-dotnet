# Recommendations in .NET

A small, working proof of concept of the idea behind "people like you also watched", written in C# with ASP.NET Core and ML.NET.

It is the same core idea Netflix made famous (collaborative filtering with matrix factorization). It is not Netflix's system: theirs uses much bigger models and many more signals. This project is for understanding the idea and seeing it run.

## The idea in one minute

Picture a big table: one row per user, one column per movie, and a score in the cell where a user rated a movie. Most cells are empty.

**The whole job is to guess the empty cells.** The highest guesses become the recommendations.

To make the guesses, training learns a short list of numbers for every user and for every movie (16 numbers each in this project). Nobody decides what the numbers mean; the computer finds them from the ratings. The predicted score is the user's numbers multiplied with the movie's numbers and added up.

The model never looks at genres, actors or descriptions. It learns only from who rated what.

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/Recommender.Api
```

Open http://localhost:5090 and pick a user number between 1 and 400.

- Left: what this user rated.
- Right: what the model recommends next.
- Dark bar: the hidden taste the sample user was generated with. The model never sees it. It is there so you can check the model with your own eyes.

Then try a new user: type user number `9001`. You get the popular list, because the model does not know this user. Rate a few movies, press **Retrain model**, and the list becomes personal.

## Check it

```
dotnet test
```

The tests check behaviour, not just code:

| Test | What it proves |
|---|---|
| Guesses hidden ratings much better than always guessing the average | The model really learned something |
| Recommendations match the taste the user was generated with | At least 4 of every 5 top picks are from a genre the user loves |
| A disliked genre almost never reaches the top five | It also learned what to avoid |
| Movies the user already rated are not recommended | No repeats |
| A new user gets the popular list | Cold start is handled |
| A new user gets personal results after rating and retraining | New ratings change the result |

## The API

| Request | What it does |
|---|---|
| `GET /api/recommendations/{userId}?count=10` | Top movies for a user. `source` is `personal` (the model) or `popular` (fallback) |
| `GET /api/users/{userId}` | The user's ratings, and the hidden taste of a sample user |
| `GET /api/movies` | All movies |
| `POST /api/ratings` | Save a rating: `{ "userId": 9001, "movieId": 25, "score": 5 }` |
| `POST /api/model/retrain` | Train a new model now |
| `GET /api/model` | When the model was trained, on how many ratings, and its test error |

## Where to read the code

| File | What is in it |
|---|---|
| `src/Recommender.Api/Ml/ModelTrainer.cs` | Training with ML.NET matrix factorization, and how the error is measured |
| `src/Recommender.Api/Ml/RecommendationService.cs` | Scoring unseen movies, the popular fallback, swapping in a new model |
| `src/Recommender.Api/Ml/RetrainJob.cs` | Retraining on a timer |
| `src/Recommender.Api/Data/SampleData.cs` | The generated users, movies and ratings |
| `src/Recommender.Api/Program.cs` | The endpoints |

## The sample data

The data is generated in code, the same on every run: 48 invented movies in 6 genres, 400 users, 5,600 ratings. Each user loves two genres and dislikes one.

Generated data has one big advantage for learning: we know the right answer, so we can test whether the model found it. To try real data, the free [MovieLens](https://grouplens.org/datasets/movielens/) data set has the same shape (`userId, movieId, rating`).

## How it works, step by step

1. **Measure.** Hide 20% of the ratings, train on the other 80%, and see how close the guesses are to the hidden ones. The result is the *test error*: about 0.57 here, which means the usual mistake is a little over half a star. Always guessing the average is wrong by about one star.
2. **Train.** Train the real model on all the ratings.
3. **Serve.** For a request, score only the movies the user has not rated, sort, and return the top ones.
4. **Fall back.** A user the model never saw gets the most popular movies.
5. **Retrain.** A background job trains a fresh model every hour (`Retrain:IntervalMinutes` in `appsettings.json`). The new model replaces the old one in a single step, so requests never wait. If a retrain fails, the old model stays in use.

## What a real system adds

This is a proof of concept. A production system would also need:

- **A real store.** Ratings here live in memory and reset when the app restarts.
- **Signals other than ratings.** Most people never rate. Real systems learn from what was watched, finished or abandoned.
- **Two steps.** With millions of titles, a cheap step first picks a few hundred candidates, and a heavier model ranks only those.
- **Training away from the API.** Train in a separate job, save the model file, and let the API load it.
- **A/B tests.** A lower test error does not always mean people watch more. Only a test on real users answers that.
- **A better cold start.** For a new user or a new movie, use what is known about them (genre, country, device) instead of only popularity.
