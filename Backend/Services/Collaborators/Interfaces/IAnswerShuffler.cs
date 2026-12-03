namespace Backend.Services.Collaborators.Interfaces;

public interface IAnswerShuffler {
    void Shuffle<T>(T[] items);
}