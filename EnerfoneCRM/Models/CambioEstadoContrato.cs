namespace EnerfoneCRM.Models;

public class CambioEstadoContrato
{
    public CambioEstadoContrato(Contrato contrato)
    {
        ContratoId = contrato.Id;
        Cliente = contrato.NombreCliente;
        FechaActivacion = contrato.FechaActivo ?? DateTime.Today;
        FechaBaja = contrato.FechaBaja ?? DateTime.Today;
        Comision = contrato.Comision;
    }

    public int ContratoId { get; }
    public string? Cliente { get; }
    public DateTime? FechaActivacion { get; set; }
    public DateTime? FechaBaja { get; set; }
    public decimal? Comision { get; set; }

    public string? Validar(string estado) => estado switch
    {
        "Activo" when !FechaActivacion.HasValue => $"Indique la fecha de activación del contrato #{ContratoId}.",
        "Baja" when !FechaBaja.HasValue => $"Indique la fecha de baja del contrato #{ContratoId}.",
        "Act/Facturable" when !Comision.HasValue => $"Indique la comisión del contrato #{ContratoId}.",
        _ => null
    };
}
