namespace UrbiKey;

/// <summary>Error esperado que se muestra al usuario sin traza.</summary>
public class UrbiException(string message) : Exception(message);

/// <summary>Clave maestra, archivo llave o código del celular incorrectos. Cuenta como intento fallido.</summary>
public sealed class WrongCredentialsException(string message) : UrbiException(message);

/// <summary>
/// La persona eligió "0. Volver" (o Enter) en una pregunta. Nada se guardó todavía: el menú guiado
/// la atrapa y vuelve al menú principal sin mostrar error.
/// </summary>
public sealed class CancelledException() : UrbiException("Cancelado. No se hizo ningún cambio.");

/// <summary>
/// Pasaron 5 minutos sin uso con la bóveda abierta (ver Cli/IdleWatch).
/// No hereda de UrbiException a propósito: los menús atrapan UrbiException y seguirían como si nada.
/// Esta sube hasta donde se abrió la bóveda, que la cierra.
/// </summary>
public sealed class IdleTimeoutException() : Exception("Bóveda cerrada por 5 minutos sin uso.");
