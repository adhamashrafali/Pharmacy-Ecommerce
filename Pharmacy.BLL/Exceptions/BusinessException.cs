namespace Pharmacy.BLL.Exceptions;

public enum BusinessError { NotFound, Validation, RuleViolation, Forbidden, InvalidState }
// Safe bilingual messages only; never expose SQL, tokens, credentials or private storage paths.
public sealed class BusinessException(BusinessError error, string messageEn, string messageAr, string? field = null) : Exception(messageEn)
{
    public BusinessError Error { get; } = error;
    public string MessageAr { get; } = messageAr;
    public string? Field { get; } = field;
}
