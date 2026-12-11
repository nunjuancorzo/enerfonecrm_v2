using System.Globalization;

namespace EnerfoneCRM.Models;

public static class DocumentoIdentidad
{
    private const string LetrasDni = "TRWAGMYFPDXBNJZSQVHLCKE";

    public static string? Normalizar(string? documento) => documento?.Trim().ToUpperInvariant();

    public static bool EsValido(string? documento, string? tipo)
    {
        var valor = Normalizar(documento);
        if (valor == null || valor.Length != 9)
            return false;

        return tipo switch
        {
            "DNI" => valor[0] is >= '0' and <= '9' && EsDniNieValido(valor),
            "NIE" => valor[0] is 'X' or 'Y' or 'Z' && EsDniNieValido(valor),
            "CIF" => EsCifValido(valor),
            _ => false
        };
    }

    internal static bool EsDniNieValido(string documento)
    {
        if (documento.Length != 9)
            return false;

        var prefijo = documento[0] switch
        {
            'X' => "0",
            'Y' => "1",
            'Z' => "2",
            _ => null
        };
        var digitos = prefijo == null ? documento[..^1] : prefijo + documento[1..^1];
        if (digitos.Any(caracter => caracter is < '0' or > '9') ||
            !int.TryParse(digitos, NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
            return false;

        return documento[^1] == LetrasDni[numero % LetrasDni.Length];
    }

    private static bool EsCifValido(string documento)
    {
        if (!"ABCDEFGHJNPQRSUVW".Contains(documento[0]))
            return false;

        var suma = 0;
        for (var indice = 1; indice <= 7; indice++)
        {
            if (documento[indice] is < '0' or > '9')
                return false;

            var digito = documento[indice] - '0';
            if (indice % 2 != 0)
            {
                digito *= 2;
                digito = digito / 10 + digito % 10;
            }
            suma += digito;
        }

        var control = (10 - suma % 10) % 10;
        var controlNumero = documento[^1] == '0' + control;
        var controlLetra = documento[^1] == "JABCDEFGHI"[control];
        return documento[0] switch
        {
            'A' or 'B' or 'E' or 'H' => controlNumero,
            'P' or 'Q' or 'R' or 'S' or 'W' => controlLetra,
            _ => controlNumero || controlLetra
        };
    }
}
