using Backend.Models.Entities;
using Backend.Services.Collaborators;

namespace Backend.Tests;

public class QuizSubmissionEvaluatorTests {
    [Fact]
    public void ParseAnswersJson_ValidObject_ReturnsAnswers()
    {
        var answers = QuizSubmissionEvaluator.ParseAnswersJson("""{"1":[10,11],"2":[20]}""");

        Assert.Equal([10u, 11u], answers[1]);
        Assert.Equal([20u], answers[2]);
    }

    [Fact]
    public void ParseAnswersJson_InvalidJson_ThrowsInvalidJson()
    {
        var error = Assert.Throws<QuizSubmissionException>(() => QuizSubmissionEvaluator.ParseAnswersJson("{not-json"));

        Assert.Equal(QuizSubmissionError.InvalidJson, error.Error);
    }

    [Fact]
    public void ParseAnswersJson_NullOptionArray_ThrowsNullOptionArray()
    {
        var error = Assert.Throws<QuizSubmissionException>(() => QuizSubmissionEvaluator.ParseAnswersJson("""{"1":null}"""));

        Assert.Equal(QuizSubmissionError.NullOptionArray, error.Error);
    }

    [Fact]
    public void Evaluate_AllCorrect_IsPassedWithFullScore()
    {
        var questions = new[] {
            SingleChoice(1, 1, 10, 11),
            SingleChoice(2, 1, 20, 21)
        };
        var submitted = new Dictionary<uint, uint[]> {
            [1] = [10],
            [2] = [20]
        };

        var result = QuizSubmissionEvaluator.Evaluate(questions, submitted, 50m);

        Assert.Equal(100m, result.ScorePercent);
        Assert.True(result.IsPassed);
        Assert.True(result.Answers[1].IsFullyCorrect);
        Assert.True(result.Answers[2].IsFullyCorrect);
    }

    [Fact]
    public void Evaluate_AllWrong_IsFailedWithZeroScore()
    {
        var questions = new[] {
            SingleChoice(1, 2, 10, 11)
        };
        var submitted = new Dictionary<uint, uint[]> {
            [1] = [11]
        };

        var result = QuizSubmissionEvaluator.Evaluate(questions, submitted, 50m);

        Assert.Equal(0m, result.ScorePercent);
        Assert.False(result.IsPassed);
        Assert.False(result.Answers[1].IsFullyCorrect);
        Assert.Equal((ushort)0, result.Answers[1].AwardedPoints);
    }

    [Fact]
    public void Evaluate_HalfCorrect_UsesPointWeightedPercent()
    {
        var questions = new[] {
            SingleChoice(1, 1, 10, 11),
            SingleChoice(2, 3, 20, 21)
        };
        var submitted = new Dictionary<uint, uint[]> {
            [1] = [10],
            [2] = [21]
        };

        var result = QuizSubmissionEvaluator.Evaluate(questions, submitted, 50m);

        Assert.Equal(25m, result.ScorePercent);
        Assert.False(result.IsPassed);
        Assert.Equal((ushort)1, result.Answers[1].AwardedPoints);
        Assert.Equal((ushort)0, result.Answers[2].AwardedPoints);
    }

    [Fact]
    public void Evaluate_MultipleChoice_RequiresExactOptionSet()
    {
        var question = new Question {
            Id = 1,
            Type = QuestionType.MultipleChoice,
            Points = 5,
            AnswerOptions = [
                new AnswerOption { Id = 10, IsCorrect = true },
                new AnswerOption { Id = 11, IsCorrect = true },
                new AnswerOption { Id = 12, IsCorrect = false }
            ]
        };

        var partial = QuizSubmissionEvaluator.Evaluate([question], new Dictionary<uint, uint[]> { [1] = [10] }, 50m);

        var exact = QuizSubmissionEvaluator.Evaluate([question], new Dictionary<uint, uint[]> { [1] = [11, 10] }, 50m);

        Assert.False(partial.Answers[1].IsFullyCorrect);
        Assert.Equal(0m, partial.ScorePercent);
        Assert.True(exact.Answers[1].IsFullyCorrect);
        Assert.Equal(100m, exact.ScorePercent);
    }

    [Fact]
    public void Evaluate_MissingAnswer_CountsAsIncorrect()
    {
        var questions = new[] {
            SingleChoice(1, 4, 10, 11)
        };

        var result = QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]>(), 1m);

        Assert.Equal(0m, result.ScorePercent);
        Assert.False(result.IsPassed);
        Assert.Empty(result.Answers[1].SelectedOptionIds);
    }

    [Fact]
    public void Evaluate_UnknownQuestion_Throws()
    {
        var questions = new[] {
            SingleChoice(1, 1, 10, 11)
        };

        var error = Assert.Throws<QuizSubmissionException>(() => QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [99] = [10] }, 50m));

        Assert.Equal(QuizSubmissionError.UnknownQuestion, error.Error);
    }

    [Fact]
    public void Evaluate_SingleChoiceWithTwoOptions_Throws()
    {
        var questions = new[] {
            SingleChoice(1, 1, 10, 11)
        };

        var error = Assert.Throws<QuizSubmissionException>(() => QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [1] = [10, 11] }, 50m));

        Assert.Equal(QuizSubmissionError.SingleChoiceMaxOneOption, error.Error);
        Assert.Equal(1u, error.QuestionId);
    }

    [Fact]
    public void Evaluate_DuplicateOption_Throws()
    {
        var questions = new[] {
            new Question {
                Id = 1,
                Type = QuestionType.MultipleChoice,
                Points = 1,
                AnswerOptions = [
                    new AnswerOption { Id = 10, IsCorrect = true },
                    new AnswerOption { Id = 11, IsCorrect = false }
                ]
            }
        };

        var error = Assert.Throws<QuizSubmissionException>(() => QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [1] = [10, 10] }, 50m));

        Assert.Equal(QuizSubmissionError.DuplicateOption, error.Error);
        Assert.Equal(1u, error.QuestionId);
    }

    [Fact]
    public void Evaluate_OptionFromAnotherQuestion_Throws()
    {
        var questions = new[] {
            SingleChoice(1, 1, 10, 11)
        };

        var error = Assert.Throws<QuizSubmissionException>(() => QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [1] = [999] }, 50m));

        Assert.Equal(QuizSubmissionError.OptionFromAnotherQuestion, error.Error);
        Assert.Equal(1u, error.QuestionId);
    }

    private static Question SingleChoice(uint id, ushort points, uint correctOptionId, uint wrongOptionId) => new() {
        Id = id,
        Type = QuestionType.SingleChoice,
        Points = points,
        AnswerOptions = [
            new AnswerOption { Id = correctOptionId, IsCorrect = true },
            new AnswerOption { Id = wrongOptionId, IsCorrect = false }
        ]
    };
}