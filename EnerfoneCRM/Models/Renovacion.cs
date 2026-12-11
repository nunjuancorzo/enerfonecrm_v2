using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EnerfoneCRM.Models;

[Table("renovaciones_config")]
public class RenovacionesConfiguracion
{
    [Key, Column("id_empresa")]
    public int EmpresaId { get; set; }

    [Column("margen_dias_defecto")]
    public int MargenDiasDefecto { get; set; } = 61;

    [Required, MaxLength(500), Column("estados_visibles")]
    public string EstadosVisibles { get; set; } = "Activo,Act/Facturable,En liquidación,Liquidado";

    [Required, MaxLength(500), Column("estados_renovables")]
    public string EstadosRenovables { get; set; } = "Liquidado";

    [Required, MaxLength(500), Column("estados_renovado_fallido")]
    public string EstadosRenovadoFallido { get; set; } = "Cancelado";

    [Required, MaxLength(100), Column("estado_inicial_renovacion")]
    public string EstadoInicialRenovacion { get; set; } = "Pte Carga";
}

public class FiltroRenovaciones
{
    public int? MargenDias { get; set; }
    public bool SoloVencidos { get; set; }
    public bool SoloRenovables { get; set; }
    public string? Estado { get; set; }
    public string? Comercializadora { get; set; }
    public int? ColaboradorId { get; set; }
    public string? TipoSuministro { get; set; }
    public string? Buscar { get; set; }
}

public record FilaRenovacion(Contrato Contrato, DateTime FechaAniversario, int DiasRestantes,
    string Cliente, string Nif, string Colaborador, string TipoSuministro, bool PuedeRenovar);

public record DocumentacionRenovacionEstado(List<string> Pendientes, FicheroCliente? DniVigente,
    int? ClienteId, string? NifContrato);

public class DocumentacionRenovacionException(string mensaje) : ValidationException(mensaje);

public class SolicitudRenovacion
{
    public int ContratoOrigenId { get; set; }
    [Required(ErrorMessage = "Selecciona una comercializadora.")]
    public string Comercializadora { get; set; } = "";
    public int? TarifaLuzId { get; set; }
    public int? TarifaGasId { get; set; }
}

[Table("renovaciones_documentos_pendientes")]
public class DocumentoRenovacionPendiente
{
    [Key, Column("id")]
    public int Id { get; set; }
    [Column("id_empresa")]
    public int EmpresaId { get; set; }
    [Column("id_contrato")]
    public int ContratoId { get; set; }
    [Required, MaxLength(100), Column("tipo")]
    public string Tipo { get; set; } = "";
}

[Table("renovaciones_notificaciones")]
public class NotificacionRenovaciones
{
    [Key, Column("id")]
    public int Id { get; set; }
    [Column("id_empresa")]
    public int EmpresaId { get; set; }
    [Column("usuario_id")]
    public int UsuarioId { get; set; }
    [Column("pendientes")]
    public int Pendientes { get; set; }
    [Column("vencidos")]
    public int Vencidos { get; set; }
    [Column("nuevos")]
    public int Nuevos { get; set; }
    [Column("no_leida")]
    public bool NoLeida { get; set; }
    [Column("contratos")]
    public string Contratos { get; set; } = "[]";
    [Column("fecha")]
    public DateTime Fecha { get; set; }
}
