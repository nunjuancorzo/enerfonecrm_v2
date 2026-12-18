using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EnerfoneCRM.Models;

[Table("avisos_contratos_leidos")]
public class LecturaAvisosContratos
{
    [Key, Column("id")]
    public int Id { get; set; }
    [Column("id_empresa")]
    public int EmpresaId { get; set; }
    [Column("usuario_id")]
    public int UsuarioId { get; set; }
    [Column("contratos_vistos", TypeName = "longtext")]
    public string ContratosVistos { get; set; } = "{}";
}
