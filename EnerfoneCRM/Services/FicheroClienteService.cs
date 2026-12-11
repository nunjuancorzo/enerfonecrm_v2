using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services
{
    public class FicheroClienteService
    {
        private readonly DbContextProvider _dbContextProvider;

        public FicheroClienteService(DbContextProvider dbContextProvider)
        {
            _dbContextProvider = dbContextProvider;
        }

        public async Task<List<FicheroCliente>> ObtenerPorClienteAsync(int idCliente)
        {
            await using var context = _dbContextProvider.CreateDbContext();
            return await context.FicherosClientes
                .Where(f => f.IdCliente == idCliente)
                .OrderByDescending(f => f.FechaCarga)
                .Select(f => new FicheroCliente
                {
                    Id = f.Id,
                    IdCliente = f.IdCliente,
                    TipoFichero = f.TipoFichero,
                    NombreArchivo = f.NombreArchivo,
                    FechaCarga = f.FechaCarga,
                    FechaValidez = f.FechaValidez,
                    ValidezPermanente = f.ValidezPermanente,
                    NifDocumento = f.NifDocumento,
                    ContenidoArchivo = null // No cargamos el contenido en el listado
                })
                .ToListAsync();
        }

        public async Task<FicheroCliente?> ObtenerPorIdAsync(int id)
        {
            await using var context = _dbContextProvider.CreateDbContext();
            return await context.FicherosClientes.FindAsync(id);
        }

        public async Task<List<FicheroCliente>> ObtenerPorClienteYTipoAsync(int idCliente, string tipoFichero)
        {
            await using var context = _dbContextProvider.CreateDbContext();
            return await context.FicherosClientes
                .Where(f => f.IdCliente == idCliente && f.TipoFichero == tipoFichero)
                .OrderByDescending(f => f.FechaCarga)
                .Select(f => new FicheroCliente
                {
                    Id = f.Id,
                    IdCliente = f.IdCliente,
                    TipoFichero = f.TipoFichero,
                    NombreArchivo = f.NombreArchivo,
                    FechaCarga = f.FechaCarga,
                    FechaValidez = f.FechaValidez,
                    ValidezPermanente = f.ValidezPermanente,
                    NifDocumento = f.NifDocumento,
                    ContenidoArchivo = null
                })
                .ToListAsync();
        }

        public async Task<(bool exito, string mensaje, FicheroCliente? fichero)> GuardarArchivoAsync(
            int idCliente,
            string tipoFichero,
            string nombreArchivo,
            byte[] contenido,
            DateTime? fechaValidez = null,
            bool validezPermanente = false,
            string? nifDocumento = null)
        {
            var esDni = ValidezDocumentoIdentidad.EsDni(tipoFichero);
            if (esDni && !validezPermanente && !fechaValidez.HasValue)
                return (false, "Indica la fecha de validez del DNI o selecciona Permanente.", null);

            try
            {
                await using var context = _dbContextProvider.CreateDbContext();
                var cliente = await context.Clientes.FirstOrDefaultAsync(c => c.Id == idCliente);
                if (cliente == null)
                    return (false, "Cliente no encontrado.", null);
                if (!ValidezDocumentoIdentidad.AdmiteTipo(cliente, tipoFichero))
                    return (false, "El tipo de fichero no está permitido para este cliente.", null);
                if (esDni)
                {
                    if (string.IsNullOrWhiteSpace(nifDocumento))
                        nifDocumento = ValidezDocumentoIdentidad.ObtenerNif(cliente, tipoFichero);
                    if (cliente.TipoCliente == "Pyme"
                        && !string.IsNullOrWhiteSpace(nifDocumento)
                        && string.Equals(nifDocumento.Trim(), cliente.DniCif?.Trim(), StringComparison.OrdinalIgnoreCase))
                        return (false, "El DNI del representante no puede estar asociado al CIF del cliente.", null);
                }
                nifDocumento = nifDocumento?.Trim().ToUpperInvariant();
                if (esDni && string.IsNullOrWhiteSpace(nifDocumento))
                    return (false, "Indica el NIF de la persona titular del DNI.", null);
                if (nifDocumento?.Length > 20)
                    return (false, "El NIF del documento no puede superar 20 caracteres.", null);
                // Ya no eliminamos archivos anteriores, permitimos múltiples archivos del mismo tipo
                var fichero = new FicheroCliente
                {
                    IdCliente = idCliente,
                    TipoFichero = tipoFichero,
                    NombreArchivo = nombreArchivo,
                    ContenidoArchivo = contenido,
                    FechaCarga = DateTime.Now,
                    FechaValidez = fechaValidez?.Date,
                    ValidezPermanente = validezPermanente,
                    NifDocumento = nifDocumento
                };

                context.FicherosClientes.Add(fichero);
                await context.SaveChangesAsync();

                return (true, "Archivo guardado correctamente", fichero);
            }
            catch (Exception ex)
            {
                return (false, $"Error al guardar archivo: {ex.Message}", null);
            }
        }

        public async Task<FicheroCliente?> ObtenerDniVigenteAsync(string nif, DateTime hoy)
        {
            if (string.IsNullOrWhiteSpace(nif)) return null;
            await using var context = _dbContextProvider.CreateDbContext();
            return await ObtenerDniVigenteAsync(context, nif, hoy);
        }

        internal static async Task<FicheroCliente?> ObtenerDniVigenteAsync(ApplicationDbContext context, string nif, DateTime hoy)
        {
            if (string.IsNullOrWhiteSpace(nif)) return null;
            nif = nif.Trim().ToUpperInvariant();
            var fecha = hoy.Date;
            var candidatos = await context.FicherosClientes
                .Where(f => (f.TipoFichero == "DNIParticular" || f.TipoFichero == "DNIPyme")
                    && f.NifDocumento != null && f.NifDocumento.Trim().ToUpper() == nif
                    && (f.ValidezPermanente || (f.FechaValidez != null && f.FechaValidez >= fecha)))
                .OrderByDescending(f => f.ValidezPermanente)
                .ThenByDescending(f => f.FechaValidez)
                .Select(f => new FicheroCliente
                {
                    Id = f.Id, IdCliente = f.IdCliente, TipoFichero = f.TipoFichero,
                    NombreArchivo = f.NombreArchivo, FechaCarga = f.FechaCarga,
                    FechaValidez = f.FechaValidez, ValidezPermanente = f.ValidezPermanente,
                    NifDocumento = f.NifDocumento
                }).ToListAsync();
            return candidatos.FirstOrDefault(f => string.Equals(f.NifDocumento?.Trim().ToUpperInvariant(), nif, StringComparison.Ordinal));
        }

        public async Task<(bool exito, string mensaje, byte[]? contenido, string? nombreArchivo)> DescargarArchivoAsync(int idFichero)
        {
            try
            {
                await using var context = _dbContextProvider.CreateDbContext();
                var fichero = await context.FicherosClientes.FindAsync(idFichero);

                if (fichero == null)
                {
                    return (false, "Archivo no encontrado", null, null);
                }

                if (fichero.ContenidoArchivo == null)
                {
                    return (false, "Contenido del archivo no disponible", null, null);
                }

                return (true, "Archivo descargado", fichero.ContenidoArchivo, fichero.NombreArchivo);
            }
            catch (Exception ex)
            {
                return (false, $"Error al descargar archivo: {ex.Message}", null, null);
            }
        }

        public async Task<(bool exito, string mensaje)> EliminarArchivoAsync(int idFichero)
        {
            try
            {
                await using var context = _dbContextProvider.CreateDbContext();
                var fichero = await context.FicherosClientes.FindAsync(idFichero);

                if (fichero == null)
                {
                    return (false, "Archivo no encontrado");
                }

                if (await context.FicherosContratos.AnyAsync(f => f.FicheroClienteId == idFichero))
                    return (false, "No se puede eliminar el archivo porque está vinculado a un contrato.");

                context.FicherosClientes.Remove(fichero);
                await context.SaveChangesAsync();

                return (true, "Archivo eliminado correctamente");
            }
            catch (Exception ex)
            {
                return (false, $"Error al eliminar archivo: {ex.Message}");
            }
        }

        public static string ObtenerEtiquetaTipoFichero(string tipoFichero)
        {
            return tipoFichero switch
            {
                "DNIParticular" => "DNI Particular",
                "DNIPyme" => "DNI Representante (Pyme)",
                "CIFPyme" => "CIF (Pyme)",
                "EscriturasPyme" => "Escrituras (Pyme)",
                _ => tipoFichero
            };
        }

        public static string ObtenerIconoTipoFichero(string tipoFichero)
        {
            return tipoFichero switch
            {
                "DNIParticular" => "bi-person-badge",
                "DNIPyme" => "bi-person-vcard",
                "CIFPyme" => "bi-building",
                "EscriturasPyme" => "bi-file-earmark-text",
                _ => "bi-file-earmark"
            };
        }
    }
}
