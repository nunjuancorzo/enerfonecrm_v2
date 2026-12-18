using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public class ConfiguracionService
{
    private readonly DbContextProvider _dbContextProvider;
    private readonly AuthService _authService;

    public ConfiguracionService(DbContextProvider dbContextProvider, AuthService authService)
    {
        _dbContextProvider = dbContextProvider;
        _authService = authService;
    }

    public async Task<ConfiguracionEmpresa?> ObtenerConfiguracionAsync()
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.ConfiguracionesEmpresa.FirstOrDefaultAsync();
    }

    public async Task<ConfiguracionEmpresa?> ObtenerConfiguracionPorEmpresaAsync(int empresaId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.ConfiguracionesEmpresa.FirstOrDefaultAsync(c => c.Id == empresaId);
    }

    public async Task<(bool exito, string mensaje)> GuardarConfiguracionAsync(ConfiguracionEmpresa configuracion)
    {
        try
        {
            await using var context = _dbContextProvider.CreateDbContext();
            var existente = await context.ConfiguracionesEmpresa.FirstOrDefaultAsync(c => c.Id == configuracion.Id);
            
            if (existente != null)
            {
                // Actualizar existente
                existente.NombreEmpresa = configuracion.NombreEmpresa;
                existente.Cif = configuracion.Cif;
                existente.Direccion = configuracion.Direccion;
                existente.CodigoPostal = configuracion.CodigoPostal;
                existente.Ciudad = configuracion.Ciudad;
                existente.Provincia = configuracion.Provincia;
                existente.Pais = configuracion.Pais;
                existente.Telefono = configuracion.Telefono;
                existente.Email = configuracion.Email;
                existente.Web = configuracion.Web;
                existente.LogoUrl = configuracion.LogoUrl;
                existente.FechaActualizacion = DateTime.Now;
                existente.TemaVisual = configuracion.TemaVisual;
                existente.TemaColorAcento = configuracion.TemaColorAcento;
                existente.TemaColorBarra = configuracion.TemaColorBarra;
                existente.TemaColorFondo = configuracion.TemaColorFondo;
                existente.TemaVisualAnterior = configuracion.TemaVisualAnterior;
                existente.TemaAnteriorColorAcento = configuracion.TemaAnteriorColorAcento;
                existente.TemaAnteriorColorBarra = configuracion.TemaAnteriorColorBarra;
                existente.TemaAnteriorColorFondo = configuracion.TemaAnteriorColorFondo;
                existente.TemaActualizadoPor = configuracion.TemaActualizadoPor;
                existente.TemaActualizadoEn = configuracion.TemaActualizadoEn;
                
                // Configuración SMTP
                existente.SmtpServidor = configuracion.SmtpServidor;
                existente.SmtpPuerto = configuracion.SmtpPuerto;
                existente.SmtpUsuario = configuracion.SmtpUsuario;
                existente.SmtpPassword = configuracion.SmtpPassword;
                existente.SmtpUsarSsl = configuracion.SmtpUsarSsl;
                existente.SmtpEmailDesde = configuracion.SmtpEmailDesde;
                existente.SmtpNombreDesde = configuracion.SmtpNombreDesde;
                
                // Control de módulos
                existente.ModuloLiquidacionesActivo = configuracion.ModuloLiquidacionesActivo;
                existente.ModuloSipsActivo = configuracion.ModuloSipsActivo;
                existente.EnvioDocumentosFirmaAutomatico = configuracion.EnvioDocumentosFirmaAutomatico;
                
                // Formulario de Optime
                existente.FormularioOptimeHabilitado = configuracion.FormularioOptimeHabilitado;
                
                context.ConfiguracionesEmpresa.Update(existente);
            }
            else
            {
                // Crear nuevo
                context.ConfiguracionesEmpresa.Add(configuracion);
            }
            
            await context.SaveChangesAsync();
            return (true, "Configuración guardada exitosamente");
        }
        catch (Exception ex)
        {
            return (false, $"Error al guardar configuración: {ex.Message}");
        }
    }

    public async Task<(bool exito, string mensaje)> GuardarDatosEmpresaAsync(ConfiguracionEmpresa configuracion)
    {
        if (!_authService.EstaAutenticado || !_authService.EsAdministrador || _authService.EsSuperAdmin || _authService.EmpresaId <= 0)
            return (false, "Solo el administrador de la empresa puede modificar sus datos generales.");

        try
        {
            await using var context = _dbContextProvider.CreateDbContext();
            var existente = await context.ConfiguracionesEmpresa.FirstOrDefaultAsync(c => c.Id == configuracion.Id);
            if (existente == null)
            {
                existente = new ConfiguracionEmpresa();
                context.ConfiguracionesEmpresa.Add(existente);
            }

            existente.NombreEmpresa = configuracion.NombreEmpresa;
            existente.Cif = configuracion.Cif;
            existente.Direccion = configuracion.Direccion;
            existente.CodigoPostal = configuracion.CodigoPostal;
            existente.Ciudad = configuracion.Ciudad;
            existente.Provincia = configuracion.Provincia;
            existente.Pais = configuracion.Pais;
            existente.Telefono = configuracion.Telefono;
            existente.Email = configuracion.Email;
            existente.Web = configuracion.Web;
            existente.LogoUrl = configuracion.LogoUrl;
            existente.FechaActualizacion = DateTime.Now;

            context.PermitirEdicionDatosEmpresa = true;
            await context.SaveChangesAsync();
            return (true, "Datos de empresa guardados correctamente.");
        }
        catch (Exception ex)
        {
            return (false, $"Error al guardar los datos de empresa: {ex.Message}");
        }
    }
}
