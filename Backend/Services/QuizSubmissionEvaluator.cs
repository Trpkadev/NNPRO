using System.Text.Json;
using Backend.Models.Entities;

namespace Backend.Services;

public enum QuizSubmissionError {
    InvalidJson,
    JsonObjectRequired,
    NullOptionArray,
    UnknownQuestion,
    DuplicateOption,
    OptionFromAnotherQuestion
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
            if (parsed.Any(answer => answer.Value is null))
                throw new QuizSubmissionException(QuizSubmissionError.NullOptionArray);
            return parsed;
        }
        catch (JsonException)
        {
            throw new QuizSubmissionException(QuizSubmissionError.InvalidJson);
        }
    }

    public static QuizSubmissionScore Evaluate(
        IReadOnlyCollection<Question> questions,
        IReadOnlyDictionary<uint, uint[]> submittedAnswers,
        decimal passingThresholdPercent)
    {
        var questionIds = questions.Select(question => question.Id).ToHashSet();
        if (submittedAnswers.Keys.Any(questionId => !questionIds.Contains(questionId)))
            throw new QuizSubmissionException(QuizSubmissionError.UnknownQuestion);

        int totalPoints = 0;
        int awardedPoints = 0;
        Dictionary<uint, (uint[] SelectedOptionIds, bool IsFullyCorrect, ushort AwardedPoints)> answers = [];

        foreach (var question in questions)
        {
            uint[] selectedIds = submittedAnswers.GetValueOrDefault(question.Id, []);
            if (selectedIds.Distinct().Count() != selectedIds.Length)
                throw new QuizSubmissionException(QuizSubmissionError.DuplicateOption, question.Id);

            var validOptionIds = question.AnswerOptions.Select(option => option.Id).ToHashSet();
            if (selectedIds.Any(optionId => !validOptionIds.Contains(optionId)))
                throw new QuizSubmissionException(QuizSubmissionError.OptionFromAnotherQuestion, question.Id);

            uint[] correctIds = [.. question.AnswerOptions
                .Where(option => option.IsCorrect)
                .Select(option => option.Id)
                .Order()];
            uint[] selectedSorted = [.. selectedIds.Order()];

            bool isCorrect = correctIds.Length > 0 && correctIds.SequenceEqual(selectedSorted);
            ushort questionAwardedPoints = isCorrect ? question.Points : (ushort)0;

            totalPoints += question.Points;
            awardedPoints += questionAwardedPoints;
            answers.Add(question.Id, (selectedSorted, isCorrect, questionAwardedPoints));
        }

        decimal scorePercent = totalPoints == 0 ? 0m : (decimal)awardedPoints * 100 / totalPoints;
        bool isPassed = scorePercent >= passingThresholdPercent;

        return new QuizSubmissionScore(answers, scorePercent, isPassed);
    }
}
