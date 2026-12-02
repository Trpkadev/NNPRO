namespace Backend.Services.Interfaces;

public interface IAnswerShuffler {
    void Shuffle<T>(T[] items);
}
