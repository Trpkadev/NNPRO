using Backend.Models.Entities;
using Backend.Services.Collaborators;

namespace Backend.UnitTests.Services.Collaborators;

public sealed class QuizSubmissionEvaluatorTests {
    [Fact]
    public void ParseAnswersJson_ValidObject_ParsesQuestionIdsAndOptionArrays()
    {
        var parsed = QuizSubmissionEvaluator.ParseAnswersJson("""{"1":[10,11],"2":[]}""");

        parsed.Count.ShouldBe(2);
        parsed[1].ShouldBe([10u, 11u]);
        parsed[2].ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not-json", QuizSubmissionError.InvalidJson)]
    [InlineData("[1,2,3]", QuizSubmissionError.InvalidJson)]
    [InlineData("null", QuizSubmissionError.JsonObjectRequired)]
    [InlineData("""{"1":null}""", QuizSubmissionError.NullOptionArray)]
    public void ParseAnswersJson_InvalidInput_ThrowsExpectedQuizSubmissionException(string json, QuizSubmissionError expectedError)
    {
        var ex = Should.Throw<QuizSubmissionException>(() => QuizSubmissionEvaluator.ParseAnswersJson(json));
        ex.Error.ShouldBe(expectedError);
    }

    [Fact]
    public void Evaluate_MixedQuestionTypes_ComputesExactPointsRoundingAndPassFlag()
    {
        Question[] questions = [
            new() {
                Id = 1,
                Type = QuestionType.SingleChoice,
                Points = 10,
                AnswerOptions = [
                    new AnswerOption { Id = 101, Text = "A", IsCorrect = true },
                    new AnswerOption { Id = 102, Text = "B", IsCorrect = false }
                ]
            },
            new() {
                Id = 2,
                Type = QuestionType.MultipleChoice,
                Points = 10,
                AnswerOptions = [
                    new AnswerOption { Id = 201, Text = "A", IsCorrect = true },
                    new AnswerOption { Id = 202, Text = "B", IsCorrect = true },
                    new AnswerOption { Id = 203, Text = "C", IsCorrect = false }
                ]
            },
            new() {
                Id = 3,
                Type = QuestionType.TrueFalse,
                Points = 10,
                AnswerOptions = [
                    new AnswerOption { Id = 301, Text = "TRUE", IsCorrect = true },
                    new AnswerOption { Id = 302, Text = "FALSE", IsCorrect = false }
                ]
            }
        ];

        // Q1 correct (10), Q2 correct in reversed order (10), Q3 omitted (0) => 20/30 = 66.67%
        var submitted = new Dictionary<uint, uint[]> {
            [1] = [101],
            [2] = [202, 201]
        };

        var result = QuizSubmissionEvaluator.Evaluate(questions, submitted, passingThresholdPercent: 66.67m);

        result.ScorePercent.ShouldBe(66.67m);
        result.IsPassed.ShouldBeTrue();
        result.Answers[1].SelectedOptionIds.ShouldBe([101u]);
        result.Answers[1].IsFullyCorrect.ShouldBeTrue();
        result.Answers[1].AwardedPoints.ShouldBe((ushort)10);
        result.Answers[2].SelectedOptionIds.ShouldBe([201u, 202u]);
        result.Answers[2].IsFullyCorrect.ShouldBeTrue();
        result.Answers[2].AwardedPoints.ShouldBe((ushort)10);
        result.Answers[3].SelectedOptionIds.ShouldBeEmpty();
        result.Answers[3].IsFullyCorrect.ShouldBeFalse();
        result.Answers[3].AwardedPoints.ShouldBe((ushort)0);

        // Partial MultipleChoice gets 0 points (all-or-nothing)
        var partial = new Dictionary<uint, uint[]> { [1] = [101], [2] = [201], [3] = [302] };
        var partialResult = QuizSubmissionEvaluator.Evaluate(questions, partial, passingThresholdPercent: 50m);
        partialResult.ScorePercent.ShouldBe(33.33m);
        partialResult.IsPassed.ShouldBeFalse();
        partialResult.Answers[2].IsFullyCorrect.ShouldBeFalse();
        partialResult.Answers[2].AwardedPoints.ShouldBe((ushort)0);
    }

    [Fact]
    public void Evaluate_ZeroTotalPointsOrNoCorrectOptions_HandlesGracefully()
    {
        Question[] questions = [
            new() {
                Id = 1,
                Type = QuestionType.SingleChoice,
                Points = 0,
                AnswerOptions = [new AnswerOption { Id = 11, Text = "A", IsCorrect = false }]
            }
        ];

        var result = QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]>(), passingThresholdPercent: 0m);
        result.ScorePercent.ShouldBe(0m);
        result.IsPassed.ShouldBeTrue();
        result.Answers[1].IsFullyCorrect.ShouldBeFalse();
    }

    [Fact]
    public void Evaluate_InvalidSubmissions_ThrowsExpectedErrorWithQuestionId()
    {
        Question[] questions = [
            new() {
                Id = 1,
                Type = QuestionType.SingleChoice,
                Points = 5,
                AnswerOptions = [
                    new AnswerOption { Id = 10, Text = "A", IsCorrect = true },
                    new AnswerOption { Id = 11, Text = "B", IsCorrect = false }
                ]
            },
            new() {
                Id = 2,
                Type = QuestionType.TrueFalse,
                Points = 5,
                AnswerOptions = [
                    new AnswerOption { Id = 20, Text = "TRUE", IsCorrect = true },
                    new AnswerOption { Id = 21, Text = "FALSE", IsCorrect = false }
                ]
            }
        ];

        Should.Throw<QuizSubmissionException>(() =>
            QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [999] = [10] }, 50m))
            .Error.ShouldBe(QuizSubmissionError.UnknownQuestion);

        var dupEx = Should.Throw<QuizSubmissionException>(() =>
            QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [1] = [10, 10] }, 50m));
        dupEx.Error.ShouldBe(QuizSubmissionError.DuplicateOption);
        dupEx.QuestionId.ShouldBe(1u);

        var multiOnScEx = Should.Throw<QuizSubmissionException>(() =>
            QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [1] = [10, 11] }, 50m));
        multiOnScEx.Error.ShouldBe(QuizSubmissionError.SingleChoiceMaxOneOption);
        multiOnScEx.QuestionId.ShouldBe(1u);

        var multiOnTfEx = Should.Throw<QuizSubmissionException>(() =>
            QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [2] = [20, 21] }, 50m));
        multiOnTfEx.Error.ShouldBe(QuizSubmissionError.SingleChoiceMaxOneOption);
        multiOnTfEx.QuestionId.ShouldBe(2u);

        var wrongOptionEx = Should.Throw<QuizSubmissionException>(() =>
            QuizSubmissionEvaluator.Evaluate(questions, new Dictionary<uint, uint[]> { [1] = [20] }, 50m));
        wrongOptionEx.Error.ShouldBe(QuizSubmissionError.OptionFromAnotherQuestion);
        wrongOptionEx.QuestionId.ShouldBe(1u);
    }
}
