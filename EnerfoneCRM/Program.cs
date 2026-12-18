using EnerfoneCRM.Components;
using EnerfoneCRM.Data;
using EnerfoneCRM.Services;
using Microsoft.EntityFrameworkCore;
using Blazored.SessionStorage;
using Blazored.LocalStorage;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Agregar HttpContextAccessor para acceder al hostname
builder.Services.AddHttpContextAccessor();

var storagePathGemini = builder.Configuration.GetValue<string>("StoragePath");
if (string.IsNullOrWhiteSpace(storagePathGemini))
    storagePathGemini = Path.Combine(builder.Environment.ContentRootPath, "storage");
var geminiSecretsPath = builder.Configuration.GetValue<string>("Gemini:SecretsDirectory");
if (string.IsNullOrWhiteSpace(geminiSecretsPath))
    geminiSecretsPath = Path.Combine(storagePathGemini, "gemini-secrets");
var dataProtectionKeysPath = builder.Configuration.GetValue<string>("DataProtection:KeysDirectory");
if (string.IsNullOrWhiteSpace(dataProtectionKeysPath))
    dataProtectionKeysPath = Path.Combine(storagePathGemini, "data-protection-keys");
Directory.CreateDirectory(geminiSecretsPath);
Directory.CreateDirectory(dataProtectionKeysPath);
if (!OperatingSystem.IsWindows())
{
    File.SetUnixFileMode(geminiSecretsPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    File.SetUnixFileMode(dataProtectionKeysPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}

var legacyDataProtectionPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ASP.NET", "DataProtection-Keys");
var legacyDataProtectionPathFull = Path.GetFullPath(legacyDataProtectionPath);
var dataProtectionKeysPathFull = Path.GetFullPath(dataProtectionKeysPath);
var rutaClaveComparador = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
try
{
    if (!legacyDataProtectionPathFull.Equals(dataProtectionKeysPathFull, rutaClaveComparador) &&
        Directory.Exists(legacyDataProtectionPath) &&
        !Directory.EnumerateFiles(dataProtectionKeysPath, "*.xml").Any())
    {
        foreach (var keyFile in Directory.EnumerateFiles(legacyDataProtectionPath, "*.xml"))
        {
            var destination = Path.Combine(dataProtectionKeysPath, Path.GetFileName(keyFile));
            if (!File.Exists(destination)) File.Copy(keyFile, destination);
        }
    }
}
catch (Exception excepcion) when (excepcion is IOException or UnauthorizedAccessException or System.Security.SecurityException)
{
    Console.WriteLine($"[DataProtection] No se pudo migrar el anillo de claves anterior: {excepcion.GetType().Name}");
}

builder.Configuration["Gemini:SecretsDirectory"] = geminiSecretsPath;
builder.Configuration["DataProtection:KeysDirectory"] = dataProtectionKeysPath;
var dataProtection = builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
if (OperatingSystem.IsWindows())
    dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);

// Configurar MySQL con selección dinámica de base de datos
builder.Services.AddDbContextFactory<ApplicationDbContext>(options =>
{
    // Configuración base - se actualizará dinámicamente en cada solicitud
    var baseConnectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    options.UseMySql(baseConnectionString, ServerVersion.AutoDetect(baseConnectionString));
});

// Agregar DbContext scoped que se crea por solicitud
builder.Services.AddScoped<ApplicationDbContext>(serviceProvider =>
{
    var httpContextAccessor = serviceProvider.GetRequiredService<IHttpContextAccessor>();
    var httpContext = httpContextAccessor.HttpContext;
    
    // Obtener hostname desde diferentes fuentes (IIS puede usar X-Forwarded-Host)
    var host = httpContext?.Request.Headers["X-Forwarded-Host"].FirstOrDefault() 
               ?? httpContext?.Request.Headers["Host"].FirstOrDefault()
               ?? httpContext?.Request.Host.Host 
               ?? "";
    
    // Log temporal para debugging (ELIMINAR EN PRODUCCIÓN)
    Console.WriteLine($"[DEBUG] Hostname detectado: {host}");
    
    // Usar base de datos de producción
    var databaseName = "enerfone_pre";
    
    Console.WriteLine($"[DEBUG] Base de datos seleccionada: {databaseName}");
    
    var configuration = serviceProvider.GetRequiredService<IConfiguration>();
    var baseConnectionString = configuration.GetConnectionString("DefaultConnection") ?? "";
    var connectionString = baseConnectionString.Replace("enerfone_pre", databaseName);
    
    var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
    optionsBuilder.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString));
    
    var empresa = serviceProvider.GetRequiredService<EmpresaContext>();
    var context = new ApplicationDbContext(optionsBuilder.Options, empresa.EmpresaId, empresa.EsSuperAdmin);
    serviceProvider.GetRequiredService<DbContextProvider>().RegistrarEventos(context);
    return context;
});

// Servicios
builder.Services.AddBlazoredSessionStorage();
builder.Services.AddBlazoredLocalStorage();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<GeminiService>();
builder.Services.AddScoped<GeminiConfiguracionService>();
builder.Services.AddScoped<GeminiFacturaService>();
builder.Services.AddScoped<GeminiDniService>();
builder.Services.AddScoped<ExplicacionComparativaService>();
builder.Services.AddScoped<VoltiService>();
builder.Services.AddScoped<EmpresaContext>();
builder.Services.AddScoped<EmpresaService>();
builder.Services.AddScoped<DbContextProvider>();
builder.Services.AddScoped<EnvironmentService>();
builder.Services.AddScoped<LogAccesoService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton(sp => MapaProvinciasEspana.Cargar(Path.Combine(sp.GetRequiredService<IWebHostEnvironment>().WebRootPath, "data-provincias-es.json")));
builder.Services.AddScoped<UsuarioService>();
builder.Services.AddScoped<SolicitudAltaUsuarioService>();
builder.Services.AddScoped<PerfilSuperAdminService>();
builder.Services.AddScoped<ConfiguracionService>();
builder.Services.AddScoped<TarifaEnergiaService>();
builder.Services.AddScoped<TarifaLuzService>();
builder.Services.AddScoped<TarifaGasService>();
builder.Services.AddScoped<TarifaTelefoniaService>();
builder.Services.AddScoped<TarifaAlarmaService>();
builder.Services.AddScoped<ServicioService>();
builder.Services.AddScoped<HistoricoCambioContratoService>();
builder.Services.AddScoped<ServicioGasService>();
builder.Services.AddScoped<ComercializadoraService>();
builder.Services.AddScoped<OperadoraService>();
builder.Services.AddScoped<EmpresaAlarmaService>();
builder.Services.AddScoped<ContratoService>();
builder.Services.AddScoped<ContratosVistosService>();
builder.Services.AddScoped<DashboardContratosService>();
builder.Services.AddScoped<RenovacionesService>();
builder.Services.AddHostedService<RenovacionesNotificacionesWorker>();
builder.Services.AddScoped<ClienteService>();
builder.Services.AddScoped<TareaPendienteService>();
builder.Services.AddScoped<FicheroClienteService>();
builder.Services.AddScoped<FicheroContratoService>();
builder.Services.AddScoped<EstadoServicioContratoService>();
builder.Services.AddScoped<ObservacionContratoService>();
builder.Services.AddScoped<LogActivacionContratoService>();
builder.Services.AddScoped<MensajeBienvenidaService>();
builder.Services.AddScoped<IncidenciaLiquidacionService>();
builder.Services.AddScoped<ComisionService>();
builder.Services.AddScoped<LiquidacionService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<IncidenciaImagenService>();
builder.Services.AddScoped<ContractSigningPdfService>();
builder.Services.AddScoped<FirmaService>();
builder.Services.AddScoped<OptimeService>();
builder.Services.AddScoped<DatosPruebaService>();
builder.Services.AddScoped<OptimeFirmaService>();
builder.Services.AddScoped<PdfLiquidacionService>();
builder.Services.AddScoped<PdfSipsService>();
builder.Services.AddScoped<PdfComparadorService>();
builder.Services.AddScoped<ComparadorCalculoService>();
builder.Services.AddScoped<OfertaService>();
builder.Services.AddScoped<OcrService>();
builder.Services.AddScoped<ImportacionDniService>();
builder.Services.AddScoped<FacturaImportacionService>();
builder.Services.AddScoped<PlantillaPreCargaService>();
builder.Services.AddScoped<HistoricoComparativaService>();
builder.Services.AddScoped<CodigoPostalService>();
builder.Services.AddScoped<RepositorioService>();

// Integración externa de incidencias (INTEGRACION.md)
builder.Services.AddHttpClient<RevolappsIncidenciasService>();
builder.Services.AddScoped<RevolappsIncidenciasService>();

// Servicio SIPS
builder.Services.AddHttpClient<SipsService>();
builder.Services.AddScoped<SipsService>();

// Configurar tamaño máximo de formularios y archivos
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 10485760; // 10MB
});

// Configurar Kestrel para permitir archivos de hasta 10MB
builder.Services.Configure<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>(options =>
{
    options.Limits.MaxRequestBodySize = 10485760; // 10MB
});

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Configurar ForwardedHeaders para IIS (necesario para detectar hostname correctamente)
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto
});

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.Use(async (httpContext, next) =>
{
    if (!httpContext.Request.Path.StartsWithSegments("/storage"))
    {
        await next();
        return;
    }
    try
    {
        var token = httpContext.Request.Cookies["crm_empresa_session"];
        if (string.IsNullOrEmpty(token)) throw new UnauthorizedAccessException();
        var protector = httpContext.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector("EnerfoneCRM.SesionEmpresas.v1");
        var sesion = JsonSerializer.Deserialize<AuthService.SesionProtegida>(protector.Unprotect(Uri.UnescapeDataString(token)));
        if (sesion == null || sesion.CaducidadUtc <= DateTime.UtcNow || sesion.EmpresaId <= 0) throw new UnauthorizedAccessException();
        var segmentos = httpContext.Request.Path.Value!.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var empresaId = builder.Configuration.GetValue("Empresas:EmpresaDatosExistentesId", 1);
        if (segmentos.Length > 1 && segmentos[1] == "empresas")
        {
            if (segmentos.Length < 4 || !int.TryParse(segmentos[2], out empresaId)) throw new UnauthorizedAccessException();
        }
        if (empresaId != sesion.EmpresaId) throw new UnauthorizedAccessException();
        var provider = httpContext.RequestServices.GetRequiredService<DbContextProvider>();
        await using var context = provider.CreateAuthenticationDbContext();
        if (!await context.Empresas.AnyAsync(empresa => empresa.Id == empresaId && empresa.Activa)) throw new UnauthorizedAccessException();
        if (sesion.UsuarioId != -1 && !await context.Usuarios.AnyAsync(usuario => usuario.Id == sesion.UsuarioId && usuario.EmpresaId == empresaId && usuario.Activo))
            throw new UnauthorizedAccessException();
        httpContext.Response.Headers.CacheControl = "private, no-store";
    }
    catch
    {
        httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next();
});
app.UseStaticFiles();

// Configurar archivos estáticos desde almacenamiento externo
var storagePath = builder.Configuration.GetValue<string>("StoragePath");
if (string.IsNullOrEmpty(storagePath))
{
    // En desarrollo, usar carpeta storage dentro del proyecto
    storagePath = Path.Combine(Directory.GetCurrentDirectory(), "storage");
}

if (!Directory.Exists(storagePath))
{
    Directory.CreateDirectory(storagePath);
}

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(storagePath),
    RequestPath = "/storage"
});

app.UseAntiforgery();

// ============================================================================
// API de Tarifas - Endpoints para aplicaciones externas
// ============================================================================
// Middleware de validación de API Key
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        var apiKey = context.Request.Headers["X-API-Key"].FirstOrDefault();
        
        // Validar API Key (configurar en appsettings.json)
        var validApiKey = context.RequestServices.GetRequiredService<IConfiguration>().GetValue<string>("ApiKey:Tariffs");
        
        if (string.IsNullOrEmpty(validApiKey) || apiKey != validApiKey)
        {
            context.Response.StatusCode = 401;
            await context.Response.WriteAsJsonAsync(new { error = "API Key inválida o ausente" });
            return;
        }
    }
    
    await next();
});

// Endpoint: GET /api/tarifas/gas
app.MapGet("/api/tarifas/gas", async (TarifaGasService service) =>
{
    try
    {
        var tarifas = await service.ObtenerActivasAsync();
        return Results.Ok(new 
        { 
            success = true,
            count = tarifas.Count,
            data = tarifas
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("GetTarifasGas")
.Produces(200)
.Produces(401)
.WithDescription("Obtiene todas las tarifas de gas activas")
.RequireAuthorization();

// Endpoint: GET /api/tarifas/energia
app.MapGet("/api/tarifas/energia", async (TarifaEnergiaService service) =>
{
    try
    {
        var tarifas = await service.ObtenerTodasAsync();
        return Results.Ok(new 
        { 
            success = true,
            count = tarifas.Count,
            data = tarifas
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("GetTarifasEnergia")

.Produces(200)
.Produces(401)
.WithDescription("Obtiene todas las tarifas de energía");

// Endpoint: GET /api/tarifas/luz
app.MapGet("/api/tarifas/luz", async (TarifaLuzService service) =>
{
    try
    {
        var tarifas = await service.ObtenerActivasAsync();
        return Results.Ok(new 
        { 
            success = true,
            count = tarifas.Count,
            data = tarifas
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("GetTarifasLuz")

.Produces(200)
.Produces(401)
.WithDescription("Obtiene todas las tarifas de luz activas");

// Endpoint: GET /api/tarifas/telefonia
app.MapGet("/api/tarifas/telefonia", async (TarifaTelefoniaService service) =>
{
    try
    {
        var tarifas = await service.ObtenerTodasAsync();
        return Results.Ok(new 
        { 
            success = true,
            count = tarifas.Count,
            data = tarifas
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("GetTarifasTelefonia")

.Produces(200)
.Produces(401)
.WithDescription("Obtiene todas las tarifas de telefonía");

// Endpoint: GET /api/tarifas/alarmas
app.MapGet("/api/tarifas/alarmas", async (TarifaAlarmaService service) =>
{
    try
    {
        var tarifas = await service.ObtenerTodasAsync();
        return Results.Ok(new 
        { 
            success = true,
            count = tarifas.Count,
            data = tarifas
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("GetTarifasAlarmas")

.Produces<dynamic>(200)
.Produces(401)
.WithDescription("Obtiene todas las tarifas de alarmas activas");

// Endpoint: GET /api/tarifas/todas (todas las tarifas consolidadas)
app.MapGet("/api/tarifas/todas", async (
    TarifaGasService gasService,
    TarifaEnergiaService energiaService,
    TarifaLuzService luzService,
    TarifaTelefoniaService telefoniaService,
    TarifaAlarmaService alarmaService) =>
{
    try
    {
        var gas = await gasService.ObtenerActivasAsync();
        var energia = await energiaService.ObtenerTodasAsync();
        var luz = await luzService.ObtenerActivasAsync();
        var telefonia = await telefoniaService.ObtenerTodasAsync();
        var alarmas = await alarmaService.ObtenerTodasAsync();
        
        return Results.Ok(new 
        {
            success = true,
            timestamp = DateTime.UtcNow,
            totales = new
            {
                gas = gas.Count,
                energia = energia.Count,
                luz = luz.Count,
                telefonia = telefonia.Count,
                alarmas = alarmas.Count
            },
            tarifas = new
            {
                gas,
                energia,
                luz,
                telefonia,
                alarmas
            }
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("GetTodasLasTarifas")

.Produces(200)
.Produces(401)
.WithDescription("Obtiene todas las tarifas consolidadas (gas, energía, luz, telefonía, alarmas)");

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// NOTA: Sincronización de entidades comentada para evitar duplicación de carpetas en el repositorio
// Los logos se gestionan desde la base de datos, no es necesario crear carpetas automáticamente
// using (var scope = app.Services.CreateScope())
// {
//     var repositorioService = scope.ServiceProvider.GetRequiredService<RepositorioService>();
//     await repositorioService.SincronizarEntidadesExistentes();
// }

app.Run();
