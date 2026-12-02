namespace Backend.Services.Collaborators.Interfaces;

public interface IPaginationPolicy {
    int MaxUnpagedItems { get; }
}