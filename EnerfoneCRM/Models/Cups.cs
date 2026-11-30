using System.Text.RegularExpressions;

namespace EnerfoneCRM.Models;

public static class Cups
{
    public static string? Normalizar(string? valor) =>
        valor == null ? null : new string(valor.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    public static bool EsValido(string? valor) =>
        string.IsNullOrEmpty(valor) || Regex.IsMatch(valor, @"\AES[0-9]{16}[A-Z]{2}(?:[A-Z0-9]{2})?\z");
}
