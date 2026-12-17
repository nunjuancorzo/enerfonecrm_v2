using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EnerfoneCRM.Models;

[Table("solicitudes_alta_usuario")]
public class SolicitudAltaUsuario
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("id_empresa")] public int EmpresaId { get; set; }
    [Required, StringLength(64), Column("token_hash")] public string TokenHash { get; set; } = "";
    [Required, StringLength(45), Column("email")] public string Email { get; set; } = "";
    [Required, StringLength(45), Column("rol")] public string Rol { get; set; } = "";
    [Column("fecha_creacion_utc")] public DateTime FechaCreacionUtc { get; set; }
    [Column("fecha_caducidad_utc")] public DateTime FechaCaducidadUtc { get; set; }
    [Column("fecha_completada_utc"), ConcurrencyCheck] public DateTime? FechaCompletadaUtc { get; set; }
}
