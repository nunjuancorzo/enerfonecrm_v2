using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;

namespace EnerfoneCRM.Models
{
    [Table("clientes_simple")]
    public class Cliente : IValidatableObject
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("tipo_cliente")]
        [Required(ErrorMessage = "El tipo de cliente es obligatorio")]
        public string? TipoCliente { get; set; }

        [Column("nombre")]
        [Required(ErrorMessage = "El nombre es obligatorio")]
        [MaxLength(255)]
        public string? Nombre { get; set; }

        [Column("apellidos")]
        [MaxLength(255)]
        public string? Apellidos { get; set; }

        [Column("dni_cif")]
        [MaxLength(50)]
        public string? DniCif { get; set; }

        [Column("nacionalidad")]
        [MaxLength(100)]
        public string? Nacionalidad { get; set; }

        [Column("tipo_documento_identidad")]
        [StringLength(10)]
        public string TipoDocumentoIdentidad { get; set; } = "DNI";

        [Column("empresa")]
        [MaxLength(255)]
        public string? Empresa { get; set; }

        [Column("cif")]
        [MaxLength(20)]
        public string? Cif { get; set; }

        [Column("cnae")]
        [MaxLength(10)]
        public string? Cnae { get; set; }

        [Column("dni_representante")]
        [MaxLength(50)]
        public string? Dni { get; set; }

        [Column("email")]
        [MaxLength(255)]
        [EmailAddress(ErrorMessage = "Email no válido")]
        public string? Email { get; set; }

        [Column("telefono")]
        [RegularExpression(@"^(?:[0-9]{9}|\+[1-9][0-9]{7,14})$", ErrorMessage = "El teléfono debe tener nueve dígitos o un prefijo internacional (+) y no contener espacios.")]
        [MaxLength(20)]
        public string? Telefono { get; set; }

        [Column("tipo_via")]
        [MaxLength(50)]
        public string? TipoVia { get; set; }

        [Column("direccion")]
        [MaxLength(500)]
        public string? Direccion { get; set; }

        [Column("numero")]
        [MaxLength(20)]
        public string? Numero { get; set; }

        [Column("escalera")]
        [MaxLength(10)]
        public string? Escalera { get; set; }

        [Column("piso")]
        [MaxLength(10)]
        public string? Piso { get; set; }

        [Column("puerta")]
        [MaxLength(10)]
        public string? Puerta { get; set; }

        [Column("aclarador")]
        [MaxLength(255)]
        public string? Aclarador { get; set; }

        [Column("poblacion")]
        [MaxLength(100)]
        public string? Poblacion { get; set; }

        [Column("ciudad")]
        [MaxLength(100)]
        public string? Ciudad { get; set; }

        [Column("provincia")]
        [MaxLength(100)]
        public string? Provincia { get; set; }

        [Column("pais")]
        [MaxLength(100)]
        public string? Pais { get; set; }

        [Column("codigo_postal")]
        [MaxLength(10)]
        public string? CodigoPostal { get; set; }

        [Column("iban")]
        [MaxLength(24)]
        public string? Iban { get; set; }

        [Column("representante")]
        [MaxLength(255)]
        public string? Representante { get; set; }

        [Column("comercial")]
        [MaxLength(255)]
        public string? Comercial { get; set; }

        [Column("observaciones")]
        public string? Observaciones { get; set; }

        [Column("fecha_alta")]
        public DateTime? FechaAlta { get; set; }

        [Column("procedencia")]
        [MaxLength(50)]
        public string? Procedencia { get; set; }

        [Column("copia_recibo_bancario")]
        [MaxLength(500)]
        public string? CopiaReciboBancario { get; set; }

        [Column("id_usuario")]
        public int? IdUsuario { get; set; }

        [NotMapped]
        public string? NombreUsuario { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(DniCif))
                yield return new ValidationResult("El DNI, NIE o CIF es obligatorio.", new[] { nameof(DniCif) });
            else if (!DocumentoIdentidad.EsValido(DniCif, TipoCliente == "Pyme" ? "CIF" : TipoDocumentoIdentidad))
                yield return new ValidationResult("El DNI, NIE o CIF del cliente no es válido. Comprueba el formato, el tipo de documento y su carácter de control.", new[] { nameof(DniCif) });
            if (string.IsNullOrWhiteSpace(Email))
                yield return new ValidationResult("El email es obligatorio.", new[] { nameof(Email) });
            if (string.IsNullOrWhiteSpace(Telefono))
                yield return new ValidationResult("El teléfono es obligatorio.", new[] { nameof(Telefono) });
            if (string.IsNullOrWhiteSpace(TipoVia))
                yield return new ValidationResult("El tipo de vía es obligatorio.", new[] { nameof(TipoVia) });
            if (string.IsNullOrWhiteSpace(Direccion))
                yield return new ValidationResult("La dirección es obligatoria.", new[] { nameof(Direccion) });
            if (string.IsNullOrWhiteSpace(Numero))
                yield return new ValidationResult("El número de la dirección es obligatorio.", new[] { nameof(Numero) });
            if (string.IsNullOrWhiteSpace(CodigoPostal))
                yield return new ValidationResult("El código postal es obligatorio.", new[] { nameof(CodigoPostal) });
            if (string.IsNullOrWhiteSpace(Poblacion))
                yield return new ValidationResult("La localidad es obligatoria.", new[] { nameof(Poblacion) });
            if (string.IsNullOrWhiteSpace(Provincia))
                yield return new ValidationResult("La provincia es obligatoria.", new[] { nameof(Provincia) });
            if (string.IsNullOrWhiteSpace(Iban))
                yield return new ValidationResult("El IBAN es obligatorio.", new[] { nameof(Iban) });
            if (TipoCliente != "Pyme" && TipoDocumentoIdentidad == "NIE" && string.IsNullOrWhiteSpace(Nacionalidad))
                yield return new ValidationResult("La nacionalidad es obligatoria para un NIE.", new[] { nameof(Nacionalidad) });
            if (TipoCliente is "Pyme" or "Autonomo")
            {
                if (string.IsNullOrWhiteSpace(Representante))
                    yield return new ValidationResult("El representante es obligatorio.", new[] { nameof(Representante) });
                if (string.IsNullOrWhiteSpace(Dni))
                    yield return new ValidationResult("El DNI del representante es obligatorio.", new[] { nameof(Dni) });
                if (string.IsNullOrWhiteSpace(Cnae))
                    yield return new ValidationResult("El CNAE es obligatorio.", new[] { nameof(Cnae) });
            }
        }

        public void NormalizarTelefono() =>
            Telefono = Telefono == null ? null : new string(Telefono.Where(c => !char.IsWhiteSpace(c)).ToArray());

        public bool AdmiteTipoFichero(string tipo) => TipoCliente != "Particular" || tipo == "DNIParticular" || tipo == "ReciboBancario";

        public static bool EsNIE(string? documento)
        {
            var identificador = documento?.Trim();
            return !string.IsNullOrEmpty(identificador) &&
                (identificador.StartsWith("X", StringComparison.OrdinalIgnoreCase) ||
                 identificador.StartsWith("Y", StringComparison.OrdinalIgnoreCase) ||
                 identificador.StartsWith("Z", StringComparison.OrdinalIgnoreCase));
        }
    }
}
