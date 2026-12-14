using Backend.Configuration;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class QuizShufflerTests {
    private readonly QuizShuffler _shuffler = new(Options.Create(new JwtOptions {
        SecretKey = "0123456789abcdef0123456789abcdef",
        Issuer = "test-issuer",
        Audience = "test-audience",
        AccessTokenExpirationMinutes = 15,
        RefreshTokenExpirationDays = 7,
        MaxActiveSessionsPerUser = 10,
        ConcurrentRotationGraceSeconds = 5
    }));

    private static List<Question> SampleQuestions() => [.. Enumerable.Range(1, 15).Select(i => new Question { Id = (uint)i })];

    [Fact]
    public void OrderQuestions_is_deterministic_for_same_key()
    {
        var items = SampleQuestions();

        uint[] first = _shuffler.OrderQuestions(items, q => q.Id, 42).Select(q => q.Id).ToArray();
        uint[] second = _shuffler.OrderQuestions(items, q => q.Id, 42).Select(q => q.Id).ToArray();
        uint[] otherKey = _shuffler.OrderQuestions(items, q => q.Id, 43).Select(q => q.Id).ToArray();

        Assert.Equal(first, second);
        Assert.NotEqual(first, otherKey);
        Assert.Equal(items.Select(q => q.Id), first.OrderBy(id => id));
    }

    [Fact]
    public void OrderOptions_depends_on_question_id()
    {
        var items = SampleQuestions();

        uint[] forQ7 = [
            .. _shuffler.OrderOptions(items, q => q.Id, 42, 7)
                .Select(q => q.Id)
        ];
        uint[] forQ7Again = [
            .. _shuffler.OrderOptions(items, q => q.Id, 42, 7)
                .Select(q => q.Id)
        ];
        uint[] forQ50 = [
            .. _shuffler.OrderOptions(items, q => q.Id, 42, 50)
                .Select(q => q.Id)
        ];

        Assert.Equal(forQ7, forQ7Again);
        Assert.NotEqual(forQ7, forQ50);
    }
}