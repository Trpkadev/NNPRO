namespace Backend.Services.Collaborators;

internal static class QuizShuffleHelper {
    public static long GetQuestionSeed(uint shuffleKey) => (shuffleKey * 1103515245L + 12345L) % 2147483647L;

    public static long GetOptionSeed(uint shuffleKey, uint questionId) => (shuffleKey * 1103515245L + questionId * 22695477L + 12345L) % 2147483647L;

    public static long GetOrderKey(uint entityId, long seed) => (entityId % 2147483647L * 2654435761L + seed) % 2147483647L;
}