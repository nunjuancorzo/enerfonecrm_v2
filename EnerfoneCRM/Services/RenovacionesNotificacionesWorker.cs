using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public class RenovacionesNotificacionesWorker(IServiceScopeFactory scopes,
    ILogger<RenovacionesNotificacionesWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ActualizarAsync(stoppingToken);
            }
            catch (DbException ex)
            {
                logger.LogError(ex, "No se pudieron actualizar las notificaciones diarias de renovaciones.");
            }
            catch (DbUpdateException ex)
            {
                logger.LogError(ex, "No se pudieron guardar las notificaciones diarias de renovaciones.");
            }
            var ahora = DateTime.Now;
            var siguiente = ahora.Date.AddHours(8);
            if (siguiente <= ahora) siguiente = siguiente.AddDays(1);
            await Task.Delay(siguiente - ahora, stoppingToken);
        }
    }

    private async Task ActualizarAsync(CancellationToken cancellationToken)
    {
        using var consulta = scopes.CreateScope();
        var provider = consulta.ServiceProvider.GetRequiredService<DbContextProvider>();
        await using var context = provider.CreatePublicDbContext();
        var empresas = await context.Empresas.Where(e => e.Activa).Select(e => e.Id).ToListAsync(cancellationToken);
        foreach (var id in empresas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<EmpresaContext>().Establecer(id, false);
            await RenovacionesService.ActualizarEmpresaAsync(scope.ServiceProvider.GetRequiredService<DbContextProvider>());
        }
    }
}
