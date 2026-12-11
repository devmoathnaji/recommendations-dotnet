namespace Recommender.Api.Data;

public record Movie(int Id, string Title, string Genre);

/// <summary>One fact: this user gave this movie this score (0.5 to 5).</summary>
public record Rating(int UserId, int MovieId, float Score);
