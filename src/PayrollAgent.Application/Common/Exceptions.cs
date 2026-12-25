namespace PayrollAgent.Application.Common;

/// <summary>Maps to HTTP 404.</summary>
public sealed class NotFoundException(string message) : Exception(message);

/// <summary>Maps to HTTP 409.</summary>
public sealed class ConflictException(string message) : Exception(message);

/// <summary>Maps to HTTP 403.</summary>
public sealed class ForbiddenException(string message) : Exception(message);

/// <summary>The user has no business profile yet. Maps to HTTP 409 with a hint to create one.</summary>
public sealed class BusinessNotSetUpException()
    : Exception("Set up the business profile first: POST /api/v1/business.");
