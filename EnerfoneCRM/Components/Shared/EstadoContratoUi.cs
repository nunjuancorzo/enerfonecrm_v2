namespace EnerfoneCRM.Components.Shared;

/// <summary>Clases de insignia para los estados de contrato (tonos suaves definidos en voltia.css).</summary>
public static class EstadoContratoUi
{
    public static string Clase(string? estado) => estado?.Trim().ToLowerInvariant() switch
    {
        "pte carga" => "bg-warning",
        "solicitado" => "bg-orange",
        "pte firma" => "bg-warning",
        "en incidencia" => "bg-warning",
        "pte documentación" => "bg-purple",
        "pte validación" => "bg-light-blue",
        "en curso" => "bg-orange",
        "en activación" => "bg-primary",
        "en tramitación" => "bg-pink",
        "activo" => "bg-primary",
        "act/facturable" => "bg-success",
        "en liquidación" => "bg-indigo",
        "liquidado" => "bg-dark",
        "baja" => "bg-danger",
        "cancelado" => "bg-danger",
        "scoring" => "bg-danger",
        "retrocomision" => "bg-orange",
        _ => "bg-secondary"
    };
}
