namespace BTQMS.Domain.Exceptions;

public class DomainException : Exception
{
    public string Code { get; }
    public DomainException(string message, string code = "DOMAIN_ERROR")
        : base(message) => Code = code;
}

public class InsufficientStockException : DomainException
{
    public int VariantId    { get; }
    public int Requested    { get; }
    public int Available    { get; }
    public InsufficientStockException(int variantId, int requested, int available)
        : base($"Variant {variantId} has only {available} units available (requested {requested}).",
               "INSUFFICIENT_STOCK")
    {
        VariantId = variantId;
        Requested = requested;
        Available = available;
    }
}

public class NotFoundException : DomainException
{
    public NotFoundException(string entity, object id)
        : base($"{entity} with id '{id}' was not found.", "NOT_FOUND") { }
}

public class UnauthorizedException : DomainException
{
    public UnauthorizedException(string action)
        : base($"You do not have permission to perform: {action}", "FORBIDDEN_ROLE") { }
}

public class BusinessRuleException : DomainException
{
    public BusinessRuleException(string message, string code)
        : base(message, code) { }
}
