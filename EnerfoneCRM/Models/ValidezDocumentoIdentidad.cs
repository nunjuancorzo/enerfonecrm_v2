namespace EnerfoneCRM.Models;

public class ValidezDocumentoIdentidad
{
    public DateTime? FechaValidez { get; set; }
    public bool ValidezPermanente { get; set; }

    public bool Informada => ValidezPermanente || FechaValidez.HasValue;
    public bool EstaVigente(DateTime hoy) => ValidezPermanente || (FechaValidez.HasValue && FechaValidez.Value.Date >= hoy.Date);

    public static bool EsDni(string tipo) => tipo is "DNIParticular" or "DNIPyme";

    public static bool AdmiteTipo(Cliente cliente, string tipo) =>
        cliente.AdmiteTipoFichero(tipo) && (tipo != "DNIParticular" || cliente.TipoCliente != "Pyme");

    public static string? ObtenerNif(Cliente cliente, string tipo) => tipo switch
    {
        "DNIParticular" when cliente.TipoCliente != "Pyme" => cliente.DniCif,
        "DNIPyme" => cliente.Dni,
        _ => null
    };
}
