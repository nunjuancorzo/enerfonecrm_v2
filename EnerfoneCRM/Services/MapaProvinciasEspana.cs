using System.Text.Json;
using System.Text.Json.Serialization;

namespace EnerfoneCRM.Services;

public sealed record ProvinciaGeometria(
    [property: JsonPropertyName("cod")] string Codigo,
    [property: JsonPropertyName("d")] string Trazado,
    [property: JsonPropertyName("cx")] double CentroX,
    [property: JsonPropertyName("cy")] double CentroY);

public sealed record RecuadroMapa(
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("w")] double Ancho,
    [property: JsonPropertyName("h")] double Alto);

/// <summary>
/// Límites provinciales (CartoDB / Click That Hood) ya proyectados a SVG. El mapa se dibuja sin consultar servicios externos.
/// </summary>
public sealed class MapaProvinciasEspana
{
    [JsonPropertyName("viewBox")]
    public double[] VistaCaja { get; init; } = [690, 520];

    [JsonPropertyName("inset")]
    public RecuadroMapa Canarias { get; init; } = new(0, 0, 0, 0);

    [JsonPropertyName("provincias")]
    public List<ProvinciaGeometria> Provincias { get; init; } = new();

    public double Ancho => VistaCaja[0];
    public double Alto => VistaCaja[1];

    public static MapaProvinciasEspana Cargar(string ruta)
    {
        try
        {
            using var flujo = File.OpenRead(ruta);
            return JsonSerializer.Deserialize<MapaProvinciasEspana>(flujo) ?? new MapaProvinciasEspana();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new MapaProvinciasEspana();
        }
    }
}
