using Backend.Services.Collaborators.Interfaces;

namespace Backend.Services.Collaborators;

public sealed class AnswerShuffler : IAnswerShuffler {
    public void Shuffle<T>(T[] items) => Random.Shared.Shuffle(items);
}