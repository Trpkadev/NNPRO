namespace Backend.Services.Interfaces;

public interface IPaginationPolicy {
    int MaxUnpagedItems { get; }
}
