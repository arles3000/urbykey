namespace UrbiKey;

/// <summary>Error esperado que se muestra al usuario sin traza.</summary>
public class UrbiException(string message) : Exception(message);

/// <summary>Clave maestra, archivo llave o código del celular incorrectos. Cuenta como intento fallido.</summary>
public sealed class WrongCredentialsException(string message) : UrbiException(message);
