using System.Text.Json;
using Backend.Models.Entities;

namespace Backend.Services.Collaborators;

public enum QuizSubmissionError {
    InvalidJson,
    JsonObjectRequired,
    NullOptionArray,
    UnknownQuestion,
    DuplicateOption,
    OptionFromAnotherQuestion,
    SingleChoiceMaxOneOption
}

public sealed class QuizSubmissionException(QuizSubmissionError error, uint? questionId = null) : Exception {
    public QuizSubmissionError Error { get; } = error;
    public uint? QuestionId { get; } = questionId;
}

public sealed record QuizSubmissionScore(
    IReadOnlyDictionary<uint, (uint[] SelectedOptionIds, bool IsFullyCorrect, ushort AwardedPoints)> Answers,
    decimal ScorePercent,
    bool IsPassed);

public static class QuizSubmissionEvaluator {
    public static Dictionary<uint, uint[]> ParseAnswersJson(string answersJson)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<uint, uint[]>>(answersJson);
            if (parsed is null)
                throw new QuizSubmissionException(QuizSubmissionError.JsonObjectRequired);

            return parsed.Any(answer => answer.Value is null) ? throw new QuizSubmissionException(QuizSubmissionError.NullOptionArray) : parsed;
        }
        catch (JsonException)
        {
            throw new QuizSubmissionException(QuizSubmissionError.InvalidJson);
        }
    }

    public static QuizSubmissionScore Evaluate(IReadOnlyCollection<Question> questions, IReadOnlyDictionary<uint, uint[]> submittedAnswers, decimal passingThresholdPercent)
    {
        var questionIds = questions.Select(question => question.Id).ToHashSet();
        if (submittedAnswers.Keys.Any(questionId => !questionIds.Contains(questionId)))
            throw new QuizSubmissionException(QuizSubmissionError.UnknownQuestion);

        int totalPoints = 0;
        int awardedPoints = 0;
        Dictionary<uint, (uint[] SelectedOptionIds, bool IsFullyCorrect, ushort AwardedPoints)> answers = [];

        foreach (var question in questions)
        {
            uint[] selectedIds = [.. submittedAnswers.GetValueOrDefault(question.Id, []).Order()];
            if (selectedIds.Distinct().Count() != selectedIds.Length)
                throw new QuizSubmissionException(QuizSubmissionError.DuplicateOption, question.Id);

            if (question.Type is QuestionType.SingleChoice or QuestionType.TrueFalse && selectedIds.Length > 1)
                throw new QuizSubmissionException(QuizSubmissionError.SingleChoiceMaxOneOption, question.Id);

            var validOptionIds = question.AnswerOptions.Select(option => option.Id).ToHashSet();
            if (selectedIds.Any(optionId => !validOptionIds.Contains(optionId)))
                throw new QuizSubmissionException(QuizSubmissionError.OptionFromAnotherQuestion, question.Id);

            uint[] correctIds = [.. question.AnswerOptions.Where(option => option.IsCorrect).Select(option => option.Id).Order()];

            bool isCorrect = correctIds.Length > 0 && correctIds.SequenceEqual(selectedIds);
            ushort questionAwardedPoints = isCorrect ? question.Points : (ushort)0;

            totalPoints += question.Points;
            awardedPoints += questionAwardedPoints;
            answers.Add(question.Id, (selectedIds, isCorrect, questionAwardedPoints));
        }

        decimal scorePercent = totalPoints == 0 ? 0m : Math.Round((decimal)awardedPoints * 100 / totalPoints, 2);
        bool isPassed = scorePercent >= passingThresholdPercent;

        return new QuizSubmissionScore(answers, scorePercent, isPassed);
    }
}