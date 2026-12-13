namespace Backend.Exceptions;

public class InvalidFilterException(string filterParam) : Exception {
    public string FilterParam {
        get {
            return new string(field.Where(c => !char.IsControl(c))
                .Take(50)
                .ToArray());
        }
    } = filterParam;
}