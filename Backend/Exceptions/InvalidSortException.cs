namespace Backend.Exceptions;

public class InvalidSortException(string sortBy) : Exception {
    public string SortBy {
        get {
            return new string(field.Where(c => !char.IsControl(c))
                .Take(50)
                .ToArray());
        }
    } = sortBy;
}