namespace UrbiKey;

/// <summary>Error esperado que se muestra al usuario sin traza.</summary>
public sealed class UrbiException(string message) : Exception(message);
