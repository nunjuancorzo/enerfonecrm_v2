using Microsoft.EntityFrameworkCore;
using EnerfoneCRM.Models;
using System.Linq.Expressions;

namespace EnerfoneCRM.Data;

public class ApplicationDbContext : DbContext
{
    private int _empresaId;
    public int EmpresaId => _empresaId;
    public bool EsSuperAdmin { get; }
    internal event Action? ContratosActualizados;
    internal bool PermitirAltaUsuarioInactiva { get; set; }
    internal bool PermitirEdicionDatosEmpresa { get; set; }
    internal bool PermitirEdicionPaletaEmpresa { get; set; }
    internal bool PermitirEdicionPerfilPropio { get; set; }
    private readonly bool _autenticacion;
    private readonly bool _publico;
    private readonly bool _firma;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, int empresaId, bool esSuperAdmin = false)
        : base(options)
    {
        _empresaId = empresaId;
        EsSuperAdmin = esSuperAdmin;
    }

    internal ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, bool autenticacion)
        : base(options)
    {
        _autenticacion = autenticacion;
    }

    internal ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, bool autenticacion, bool publico)
        : base(options)
    {
        _autenticacion = autenticacion;
        _publico = publico;
    }

    internal ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, int empresaId, bool firma, string firmaContextType)
        : base(options)
    {
        _empresaId = empresaId;
        _firma = firma;
    }

    public DbSet<Empresa> Empresas { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Contrato>().Property(c => c.Estado).IsConcurrencyToken();
        modelBuilder.Entity<Contrato>().Property(c => c.RenovadoPorId).IsConcurrencyToken();
        modelBuilder.Entity<Contrato>().HasOne<Contrato>().WithMany()
            .HasForeignKey(c => c.ContratoOrigenId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Contrato>().HasOne<Contrato>().WithMany()
            .HasForeignKey(c => c.RenovadoPorId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<FicheroContrato>().HasOne<FicheroCliente>().WithMany()
            .HasForeignKey(f => f.FicheroClienteId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<RenovacionesConfiguracion>().Property(c => c.EmpresaId).ValueGeneratedNever();
        modelBuilder.Entity<NotificacionRenovaciones>()
            .HasIndex(n => new { n.EmpresaId, n.UsuarioId }).IsUnique();
        modelBuilder.Entity<LecturaAvisosContratos>()
            .HasIndex(n => new { n.EmpresaId, n.UsuarioId }).IsUnique();
        modelBuilder.Entity<LecturaAvisosContratos>()
            .Property(n => n.ContratosVistos).IsConcurrencyToken();
        modelBuilder.Entity<HistoricoLiquidacion>().Property(l => l.Estado).IsConcurrencyToken();
        modelBuilder.Entity<HistoricoLiquidacion>().Property(l => l.TotalComisiones).IsConcurrencyToken();
        modelBuilder.Entity<Usuario>().HasIndex(usuario => usuario.NombreUsuario).IsUnique();
        modelBuilder.Entity<SolicitudAltaUsuario>().HasIndex(solicitud => solicitud.TokenHash).IsUnique();
        modelBuilder.Entity<SolicitudAltaUsuario>().HasIndex(solicitud => new { solicitud.EmpresaId, solicitud.Email }).IsUnique();
        modelBuilder.Entity<SolicitudAltaUsuario>().Property(solicitud => solicitud.TokenHash).IsConcurrencyToken();
        modelBuilder.Entity<PerfilSuperAdmin>().Property(perfil => perfil.Id).ValueGeneratedNever();
        modelBuilder.Entity<PerfilSuperAdmin>().HasQueryFilter(perfil => EsSuperAdmin || (_autenticacion && !_publico));
        modelBuilder.Entity<Empresa>().HasQueryFilter(empresa => _publico || _autenticacion || EsSuperAdmin || empresa.Id == EmpresaId);
        var referencias = new Dictionary<string, Type>
        {
            ["UsuarioId"] = typeof(Usuario), ["GestorId"] = typeof(Usuario), ["JefeVentasId"] = typeof(Usuario),
            ["DirectorComercialId"] = typeof(Usuario), ["UsuarioComercialId"] = typeof(Usuario),
            ["UsuarioComercializadoraId"] = typeof(Usuario), ["ColaboradorId"] = typeof(Usuario),
            ["AdministradorId"] = typeof(Usuario), ["AprobadoPorId"] = typeof(Usuario),
            ["UsuarioColaboradorId"] = typeof(Usuario), ["UsuarioAdministradorId"] = typeof(Usuario),
            ["CreadoPorUsuarioId"] = typeof(Usuario), ["UsuarioCreacionId"] = typeof(Usuario), ["UsuarioCreadorId"] = typeof(Usuario),
            ["IdCliente"] = typeof(Cliente), ["ClienteId"] = typeof(Cliente),
            ["IdContrato"] = typeof(Contrato), ["ContratoId"] = typeof(Contrato),
            ["ComercializadoraId"] = typeof(Comercializadora), ["OperadoraId"] = typeof(Operadora),
            ["EmpresaAlarmaId"] = typeof(EmpresaAlarma), ["ServicioId"] = typeof(Servicio), ["ServicioGasId"] = typeof(ServicioGas),
            ["HistoricoLiquidacionId"] = typeof(HistoricoLiquidacion), ["LiquidacionOriginalId"] = typeof(HistoricoLiquidacion),
            ["LiquidacionDecomisionId"] = typeof(HistoricoLiquidacion), ["SolicitudFirmaId"] = typeof(SolicitudFirma),
            ["DocumentoOriginalId"] = typeof(FicheroContrato), ["DocumentoFirmadoId"] = typeof(FicheroContrato),
            ["DocumentoId"] = typeof(FicheroContrato), ["IncidenciaId"] = typeof(Incidencia), ["MensajeId"] = typeof(MensajeBienvenida)
        };
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            foreach (var property in entityType.GetProperties().ToList())
            {
                if (!referencias.TryGetValue(property.Name, out var principal) ||
                    (property.ClrType != typeof(int) && property.ClrType != typeof(int?)) ||
                    entityType.GetForeignKeys().Any(key => key.Properties.Contains(property))) continue;
                modelBuilder.Entity(entityType.ClrType).HasOne(principal).WithMany().HasForeignKey(property.Name).OnDelete(DeleteBehavior.NoAction);
            }
            if (entityType.ClrType == typeof(OptimeFirma) || entityType.ClrType == typeof(OptimeDocumento))
                modelBuilder.Entity(entityType.ClrType).HasOne(typeof(OptimeSolicitud)).WithMany().HasForeignKey("SolicitudId").OnDelete(DeleteBehavior.NoAction);
        }
        
        // Configuración específica para OptimeSolicitud
        modelBuilder.Entity<OptimeSolicitud>()
            .Property(e => e.EmpresaId)
            .HasColumnName("id_empresa");
        modelBuilder.Entity<OptimeSolicitud>()
            .HasIndex(e => e.EmpresaId)
            .HasName("idx_optime_empresa");
        
        // Configuración específica para OptimeDocumento
        modelBuilder.Entity<OptimeDocumento>()
            .Property(e => e.EmpresaId)
            .HasColumnName("id_empresa");
        
        // Configuración específica para OptimeFirma
        modelBuilder.Entity<OptimeFirma>()
            .Property(e => e.EmpresaId)
            .HasColumnName("id_empresa");
        
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(entity => entity.ClrType != typeof(Empresa) && entity.ClrType != typeof(PerfilSuperAdmin) && entity.ClrType != typeof(OptimeSolicitud) && entity.ClrType != typeof(OptimeDocumento) && entity.ClrType != typeof(OptimeFirma)).ToList())
        {
            var entity = modelBuilder.Entity(entityType.ClrType);
            entity.Property<int>("EmpresaId").HasColumnName("id_empresa").IsConcurrencyToken();
            entity.HasIndex("EmpresaId");
            var parameter = Expression.Parameter(entityType.ClrType, "registro");
            var property = Expression.Call(typeof(EF), nameof(EF.Property), new[] { typeof(int) }, parameter, Expression.Constant("EmpresaId"));
            var context = Expression.Constant(this);
            var filter = Expression.OrElse(
                Expression.Field(context, nameof(_autenticacion)),
                Expression.AndAlso(Expression.GreaterThan(Expression.Property(context, nameof(EmpresaId)), Expression.Constant(0)),
                    Expression.Equal(property, Expression.Property(context, nameof(EmpresaId)))));
            entity.HasQueryFilter(Expression.Lambda(filter, parameter));
        }
    }

    private void ValidarEmpresa()
    {
        var cambios = ChangeTracker.Entries().Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        foreach (var entry in cambios)
        {
            if (_autenticacion && !_publico)
                throw new UnauthorizedAccessException("El contexto de autenticacion es de solo lectura.");
            if (entry.Entity is PerfilSuperAdmin perfil)
            {
                if (!EsSuperAdmin)
                    throw new UnauthorizedAccessException("Solo superadmin puede editar su perfil global.");
                if (perfil.Id != 1)
                    throw new InvalidOperationException("Solo puede existir un perfil global de superadmin.");
                continue;
            }
            if (entry.Entity is Empresa)
            {
                if (!EsSuperAdmin) throw new UnauthorizedAccessException("Solo superadmin puede gestionar empresas.");
                continue;
            }
            var esRelacionDeUsuario = entry.Entity is UsuarioComercializadora or UsuarioOperadora or UsuarioEmpresaAlarma;
            var esAltaPendiente = !EsSuperAdmin && PermitirAltaUsuarioInactiva && entry.State == EntityState.Added &&
                (entry.Entity is Usuario { Activo: false } || esRelacionDeUsuario);
            var esEdicionDatosEmpresa = entry.Entity is ConfiguracionEmpresa && PermitirEdicionDatosEmpresa &&
                entry.State is EntityState.Added or EntityState.Modified;
            var esEdicionPaletaEmpresa = entry.Entity is ConfiguracionEmpresa && PermitirEdicionPaletaEmpresa &&
                entry.State == EntityState.Modified &&
                entry.Properties.Where(property => property.IsModified).All(property =>
                    property.Metadata.Name is nameof(ConfiguracionEmpresa.TemaVisual) or
                        nameof(ConfiguracionEmpresa.TemaColorAcento) or
                        nameof(ConfiguracionEmpresa.TemaColorBarra) or
                        nameof(ConfiguracionEmpresa.TemaColorFondo) or
                        nameof(ConfiguracionEmpresa.TemaVisualAnterior) or
                        nameof(ConfiguracionEmpresa.TemaAnteriorColorAcento) or
                        nameof(ConfiguracionEmpresa.TemaAnteriorColorBarra) or
                        nameof(ConfiguracionEmpresa.TemaAnteriorColorFondo) or
                        nameof(ConfiguracionEmpresa.TemaActualizadoPor) or
                        nameof(ConfiguracionEmpresa.TemaActualizadoEn) or
                        nameof(ConfiguracionEmpresa.FechaActualizacion));
            var esEdicionPerfilPropio = entry.Entity is Usuario && PermitirEdicionPerfilPropio &&
                entry.State == EntityState.Modified &&
                entry.Properties.Where(property => property.IsModified).All(property =>
                    property.Metadata.Name is nameof(Usuario.Nombre) or
                        nameof(Usuario.Apellidos) or
                        nameof(Usuario.Email) or
                        nameof(Usuario.Telefono) or
                        nameof(Usuario.PasswordHash));
            
            // En contexto público, permitir todas las operaciones sin restricciones de autorización
            if (_publico)
                continue;
                
            if ((entry.Metadata.ClrType.Name.StartsWith("Usuario", StringComparison.Ordinal) || entry.Entity is ConfiguracionEmpresa) && !EsSuperAdmin && !esAltaPendiente && !esEdicionDatosEmpresa && !esEdicionPaletaEmpresa && !esEdicionPerfilPropio)
                throw new UnauthorizedAccessException("Solo superadmin puede gestionar usuarios.");
            
            // En contexto público o firma, permitir operaciones sin validación de EmpresaId
            if (!_publico && !_firma && EmpresaId <= 0)
                throw new UnauthorizedAccessException("Debe seleccionar una empresa.");
            
            if (entry.Entity is Usuario usuario && entry.State != EntityState.Deleted &&
                usuario.NombreUsuario.Equals("superadmin", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("El nombre superadmin esta reservado.");
            
            var empresa = entry.Property("EmpresaId");
            
            // En contexto público o firma, no aplicar restricciones de EmpresaId
            if (_publico || _firma)
                continue;
                
            if (entry.State != EntityState.Added)
            {
                var stored = entry.GetDatabaseValues();
                if (stored == null || (int)stored["EmpresaId"]! != EmpresaId)
                    throw new UnauthorizedAccessException("El registro no pertenece a la empresa actual.");
                empresa.OriginalValue = EmpresaId;
            }
            if ((int)empresa.CurrentValue! != 0 && (int)empresa.CurrentValue! != EmpresaId)
                throw new UnauthorizedAccessException("No se puede cambiar la empresa de un registro.");
            empresa.CurrentValue = EmpresaId;
        }
        foreach (var entry in cambios.Where(entry => entry.Entity is not Empresa and not OptimeDocumento and not OptimeFirma && entry.State != EntityState.Deleted))
        {
            foreach (var foreignKey in entry.Metadata.GetForeignKeys())
            {
                if (entry.State != EntityState.Added && !foreignKey.Properties.Any(property => entry.Property(property.Name).IsModified)) continue;
                var values = foreignKey.Properties.Select(property => entry.Property(property.Name).CurrentValue).ToArray();
                if (values.Any(value => value == null || value is int identifier && identifier <= 0)) continue;
                var principal = Find(foreignKey.PrincipalEntityType.ClrType, values);
                if (principal == null || (int)Entry(principal).Property("EmpresaId").CurrentValue! != EmpresaId)
                    throw new UnauthorizedAccessException("La relacion no pertenece a la empresa actual.");
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var modificoContratos = ChangeTracker.Entries<Contrato>()
            .Any(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
        ValidarEmpresa();
        var resultado = base.SaveChanges(acceptAllChangesOnSuccess);
        if (modificoContratos) ContratosActualizados?.Invoke();
        return resultado;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var modificoContratos = ChangeTracker.Entries<Contrato>()
            .Any(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
        ValidarEmpresa();
        var resultado = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (modificoContratos) ContratosActualizados?.Invoke();
        return resultado;
    }

    public DbSet<Usuario> Usuarios { get; set; }
    public DbSet<SolicitudAltaUsuario> SolicitudesAltaUsuario { get; set; }
    public DbSet<PerfilSuperAdmin> PerfilesSuperAdmin { get; set; }
    public DbSet<ConfiguracionEmpresa> ConfiguracionesEmpresa { get; set; }
    public DbSet<TarifaEnergia> TarifasEnergia { get; set; }
    public DbSet<TarifaLuz> TarifasLuz { get; set; }
    public DbSet<TarifaGas> TarifasGas { get; set; }
    public DbSet<TarifaTelefonia> TarifasTelefonia { get; set; }
    public DbSet<TarifaAlarma> TarifasAlarmas { get; set; }
    public DbSet<Servicio> Servicios { get; set; }
    public DbSet<ServicioGas> ServiciosGas { get; set; }
    public DbSet<Comercializadora> Comercializadoras { get; set; }
    public DbSet<Operadora> Operadoras { get; set; }
    public DbSet<EmpresaAlarma> EmpresasAlarmas { get; set; }
    public DbSet<Contrato> Contratos { get; set; }
    public DbSet<RenovacionesConfiguracion> RenovacionesConfiguracion { get; set; }
    public DbSet<DocumentoRenovacionPendiente> DocumentosRenovacionPendientes { get; set; }
    public DbSet<NotificacionRenovaciones> NotificacionesRenovaciones { get; set; }
    public DbSet<EstadoServicioContrato> EstadosServicioContrato { get; set; }
    public DbSet<Cliente> Clientes { get; set; }
    public DbSet<TareaPendiente> TareasPendientes { get; set; }
    public DbSet<FicheroCliente> FicherosClientes { get; set; }
    public DbSet<FicheroContrato> FicherosContratos { get; set; }
    public DbSet<ObservacionContrato> ObservacionesContratos { get; set; }
    public DbSet<HistoricoCambioContrato> HistoricoCambiosContratos { get; set; }
    public DbSet<LogAcceso> LogAccesos { get; set; }
    public DbSet<UsuarioComercializadora> UsuarioComercializadoras { get; set; }
    public DbSet<UsuarioOperadora> UsuarioOperadoras { get; set; }
    public DbSet<UsuarioEmpresaAlarma> UsuarioEmpresasAlarmas { get; set; }
    public DbSet<UsuarioComisionProveedor> UsuarioComisionesProveedores { get; set; }
    public DbSet<LogActivacionContrato> LogActivacionesContratos { get; set; }
    public DbSet<MensajeBienvenida> MensajesBienvenida { get; set; }
    public DbSet<NoticiaImagen> NoticiasImagenes { get; set; }
    public DbSet<IncidenciaLiquidacion> IncidenciasLiquidacion { get; set; }
    public DbSet<HistoricoLiquidacion> HistoricoLiquidaciones { get; set; }
    public DbSet<ConfiguracionComision> ConfiguracionesComision { get; set; }
    public DbSet<DetalleComisionLiquidacion> DetallesComisionLiquidacion { get; set; }
    public DbSet<Decomision> Decomisiones { get; set; }
    public DbSet<Incidencia> Incidencias { get; set; }
    public DbSet<ComentarioIncidencia> ComentariosIncidencias { get; set; }
    public DbSet<SolicitudOferta> SolicitudesOfertas { get; set; }
    public DbSet<HistoricoSipsConsulta> HistoricoSipsConsultas { get; set; }
    public DbSet<HistoricoComparativa> HistoricoComparativas { get; set; }
    public DbSet<PlantillaPreCarga> PlantillasPreCarga { get; set; }
    public DbSet<CodigoPostal> CodigosPostales { get; set; }
    public DbSet<SolicitudFirma> SolicitudesFirma { get; set; }
    public DbSet<SolicitudFirmaEvento> SolicitudesFirmaEventos { get; set; }
    public DbSet<SolicitudFirmaColaborador> SolicitudesFirmaColaboradores { get; set; }
    public DbSet<OptimeSolicitud> OptimeSolicitudes { get; set; }
    public DbSet<OptimeDocumento> OptimeDocumentos { get; set; }
    public DbSet<OptimeFirma> OptimeFirmas { get; set; }
}
