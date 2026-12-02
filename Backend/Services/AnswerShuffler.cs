using Backend.Services.Interfaces;

namespace Backend.Services;

public sealed class AnswerShuffler : IAnswerShuffler {
    public void Shuffle<T>(T[] items) => Random.Shared.Shuffle(items);
}
