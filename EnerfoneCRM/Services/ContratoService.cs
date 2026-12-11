using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services
{
    public class ContratoService
    {
        private readonly DbContextProvider _dbContextProvider;

        public ContratoService(DbContextProvider dbContextProvider)
        {
            _dbContextProvider = dbContextProvider;
            _dbContextProvider.ContratosActualizados += NotificarContratosActualizados;
        }

        public event Action? ContratosActualizados;

        public void NotificarContratosActualizados() => ContratosActualizados?.Invoke();

        public async Task<List<Contrato>> ObtenerTodosPorTipoAsync(string tipo, string? rolUsuario = null, string? nombreUsuario = null, int? usuarioId = null)
        {
            await using var context = _dbContextProvider.CreateDbContext();
            
            Console.WriteLine($"[DEBUG ContratoService] ObtenerTodosPorTipoAsync llamado");
            Console.WriteLine($"[DEBUG ContratoService] Tipo: {tipo}");
            Console.WriteLine($"[DEBUG ContratoService] Rol: {rolUsuario}");
            Console.WriteLine($"[DEBUG ContratoService] Usuario: {nombreUsuario}");
            Console.WriteLine($"[DEBUG ContratoService] UsuarioId: {usuarioId}");
            
            // Todos los campos VARCHAR/TEXT envueltos en COALESCE para evitar NULL casting
            var sql = @"
                SELECT 
                    c.id, 
                    c.id_empresa,
                    c.es_renovacion, c.contrato_origen_id, c.numero_renovacion, c.renovado_por_id,
                    c.renovacion_comisionable, c.renovacion_descartada, c.renovacion_descartada_motivo,
                    c.renovacion_descartada_por, c.renovacion_descartada_fecha,
                    COALESCE(c.id_contrato_externo, '') as id_contrato_externo,
                    COALESCE(c.tipo, '') as tipo,
                    COALESCE(c.estado, '') as estado,
                    COALESCE(c.estadoServicio, '') as estadoServicio,
                    COALESCE(c.estadoServicioGas, '') as estadoServicioGas,
                    COALESCE(u_comercial.username, '') as comercial,
                    COALESCE(c.contratar, '') as contratar,
                    COALESCE(c.fibra_movil, '') as fibra_movil,
                    COALESCE(c.lineas_adicionales, '') as lineas_adicionales,
                    COALESCE(c.solo_fibra, '') as solo_fibra,
                    COALESCE(c.solo_movil, '') as solo_movil,
                    COALESCE(c.nombre_cliente, '') as nombre_cliente,
                    COALESCE(c.dni, '') as dni,
                    COALESCE(c.codigo_postal, '') as codigo_postal,
                    COALESCE(c.email, '') as email,
                    COALESCE(c.telefono, '') as telefono,
                    COALESCE(c.iban, '') as iban,
                    COALESCE(c.horario_contratacion, '') as horario_contratacion,
                    c.fecha_creacion,
                    COALESCE(c.en_Comercializadora, '') as en_Comercializadora,
                    COALESCE(c.en_CUPSGas, '') as en_CUPSGas,
                    c.fecha_modificacion,
                    c.comision,
                    COALESCE(c.pdf_contrato_url, '') as pdf_contrato_url,
                    c.idCliente,
                    COALESCE(c.TV, '') as TV,
                    COALESCE(c.LineaMovilPrincipal, '') as LineaMovilPrincipal,
                    COALESCE(c.TarifaLineaMovilPrincipal, '') as TarifaLineaMovilPrincipal,
                    COALESCE(c.TipoOperacion, '') as TipoOperacion,
                    COALESCE(c.Tarifa_tel, '') as Tarifa_tel,
                    c.tarifa_tel_id,
                    COALESCE(c.TipoTarifa_tel, '') as TipoTarifa_tel,
                    COALESCE(c.tipo_alarma, '') as tipo_alarma,
                    COALESCE(c.subtipo_inmueble, '') as subtipo_inmueble,
                    COALESCE(c.kit_alarma, '') as kit_alarma,
                    c.kit_alarma_id,
                    COALESCE(c.opcionales_alarma, '') as opcionales_alarma,
                    COALESCE(c.campana_alarma, '') as campana_alarma,
                    COALESCE(c.empresa_alarma, '') as empresa_alarma,
                    COALESCE(c.tipo_via_instalacion, '') as tipo_via_instalacion,
                    COALESCE(c.direccion_instalacion_alarma, '') as direccion_instalacion_alarma,
                    c.tiene_contrato_anterior,
                    COALESCE(c.numero_contrato_anterior, '') as numero_contrato_anterior,
                    COALESCE(c.compania_anterior, '') as compania_anterior,
                    c.fecha_permanencia_anterior,
                    c.usuario_comercializadora_id,
                    c.usuario_comercial_id,
                    c.servicio_id,
                    c.historico_liquidacion_id,
                    c.potencia_contratada_p1,
                    c.potencia_contratada_p2,
                    c.potencia_contratada_p3,
                    c.potencia_contratada_p4,
                    c.potencia_contratada_p5,
                    c.potencia_contratada_p6,
                    c.consumo_ultimos_12_meses,
                    c.consumo_anual_gas,
                    COALESCE(c.peaje_luz, '') as peaje_luz,
                    COALESCE(c.peaje_gas, '') as peaje_gas,
                    COALESCE(c.tipo_linea_movil_principal, '') as tipo_linea_movil_principal,
                    COALESCE(c.codigo_icc_principal, '') as codigo_icc_principal,
                    COALESCE(c.linea_movil_principal_2, '') as linea_movil_principal_2,
                    COALESCE(c.tipo_linea_movil_principal_2, '') as tipo_linea_movil_principal_2,
                    COALESCE(c.codigo_icc_principal_2, '') as codigo_icc_principal_2,
                    COALESCE(c.numero_instalacion, '') as numero_instalacion,
                    COALESCE(c.escalera_instalacion, '') as escalera_instalacion,
                    COALESCE(c.piso_instalacion, '') as piso_instalacion,
                    COALESCE(c.puerta_instalacion, '') as puerta_instalacion,
                    COALESCE(c.codigo_postal_instalacion, '') as codigo_postal_instalacion,
                    COALESCE(c.provincia_instalacion, '') as provincia_instalacion,
                    COALESCE(c.localidad_instalacion, '') as localidad_instalacion,
                    COALESCE(c.aclarador_instalacion, '') as aclarador_instalacion,
                    COALESCE(c.titular_iban_diferente, FALSE) as titular_iban_diferente,
                    COALESCE(c.titular_iban_dni, '') as titular_iban_dni,
                    COALESCE(c.titular_iban_nombre, '') as titular_iban_nombre,
                    COALESCE(c.titular_iban_numero, '') as titular_iban_numero,
                    c.fecha_activo,
                    c.fecha_baja,
                    c.fecha_alta,
                    COALESCE(c.operadora_tel, '') as operadora_tel,
                    COALESCE(c.fijo_tel, '') as fijo_tel,
                    COALESCE(c.tarifa_fibra_tel, '') as tarifa_fibra_tel,
                    c.numero_lineas_tel,
                    c.fecha_instalacion_tel,
                    COALESCE(c.horario_instalacion_tel, '') as horario_instalacion_tel,
                    COALESCE(c.telefono_linea1_tel, '') as telefono_linea1_tel,
                    COALESCE(c.tarifa_linea1_tel, '') as tarifa_linea1_tel,
                    COALESCE(c.tipo_linea1_tel, '') as tipo_linea1_tel,
                    COALESCE(c.codigo_icc_linea1_tel, '') as codigo_icc_linea1_tel,
                    COALESCE(c.telefono_linea2_tel, '') as telefono_linea2_tel,
                    COALESCE(c.tarifa_linea2_tel, '') as tarifa_linea2_tel,
                    COALESCE(c.tipo_linea2_tel, '') as tipo_linea2_tel,
                    COALESCE(c.codigo_icc_linea2_tel, '') as codigo_icc_linea2_tel,
                    COALESCE(c.telefono_linea3_tel, '') as telefono_linea3_tel,
                    COALESCE(c.tarifa_linea3_tel, '') as tarifa_linea3_tel,
                    COALESCE(c.tipo_linea3_tel, '') as tipo_linea3_tel,
                    COALESCE(c.codigo_icc_linea3_tel, '') as codigo_icc_linea3_tel,
                    COALESCE(c.telefono_linea4_tel, '') as telefono_linea4_tel,
                    COALESCE(c.tarifa_linea4_tel, '') as tarifa_linea4_tel,
                    COALESCE(c.tipo_linea4_tel, '') as tipo_linea4_tel,
                    COALESCE(c.codigo_icc_linea4_tel, '') as codigo_icc_linea4_tel,
                    COALESCE(c.telefono_linea5_tel, '') as telefono_linea5_tel,
                    COALESCE(c.tarifa_linea5_tel, '') as tarifa_linea5_tel,
                    COALESCE(c.tipo_linea5_tel, '') as tipo_linea5_tel,
                    COALESCE(c.codigo_icc_linea5_tel, '') as codigo_icc_linea5_tel,
                    COALESCE(c.telefono_linea6_tel, '') as telefono_linea6_tel,
                    COALESCE(c.tarifa_linea6_tel, '') as tarifa_linea6_tel,
                    COALESCE(c.tipo_linea6_tel, '') as tipo_linea6_tel,
                    COALESCE(c.codigo_icc_linea6_tel, '') as codigo_icc_linea6_tel,
                    COALESCE(c.telefono_linea7_tel, '') as telefono_linea7_tel,
                    COALESCE(c.tarifa_linea7_tel, '') as tarifa_linea7_tel,
                    COALESCE(c.tipo_linea7_tel, '') as tipo_linea7_tel,
                    COALESCE(c.codigo_icc_linea7_tel, '') as codigo_icc_linea7_tel,
                    COALESCE(c.telefono_linea8_tel, '') as telefono_linea8_tel,
                    COALESCE(c.tarifa_linea8_tel, '') as tarifa_linea8_tel,
                    COALESCE(c.tipo_linea8_tel, '') as tipo_linea8_tel,
                    COALESCE(c.codigo_icc_linea8_tel, '') as codigo_icc_linea8_tel,
                    COALESCE(c.telefono_linea9_tel, '') as telefono_linea9_tel,
                    COALESCE(c.tarifa_linea9_tel, '') as tarifa_linea9_tel,
                    COALESCE(c.tipo_linea9_tel, '') as tipo_linea9_tel,
                    COALESCE(c.codigo_icc_linea9_tel, '') as codigo_icc_linea9_tel,
                    COALESCE(c.telefono_linea10_tel, '') as telefono_linea10_tel,
                    COALESCE(c.tarifa_linea10_tel, '') as tarifa_linea10_tel,
                    COALESCE(c.tipo_linea10_tel, '') as tipo_linea10_tel,
                    COALESCE(c.codigo_icc_linea10_tel, '') as codigo_icc_linea10_tel,
                    COALESCE(c.telefono_linea11_tel, '') as telefono_linea11_tel,
                    COALESCE(c.tarifa_linea11_tel, '') as tarifa_linea11_tel,
                    COALESCE(c.tipo_linea11_tel, '') as tipo_linea11_tel,
                    COALESCE(c.codigo_icc_linea11_tel, '') as codigo_icc_linea11_tel,
                    COALESCE(c.telefono_linea12_tel, '') as telefono_linea12_tel,
                    COALESCE(c.tarifa_linea12_tel, '') as tarifa_linea12_tel,
                    COALESCE(c.tipo_linea12_tel, '') as tipo_linea12_tel,
                    COALESCE(c.codigo_icc_linea12_tel, '') as codigo_icc_linea12_tel,
                    COALESCE(c.telefono_linea13_tel, '') as telefono_linea13_tel,
                    COALESCE(c.tarifa_linea13_tel, '') as tarifa_linea13_tel,
                    COALESCE(c.tipo_linea13_tel, '') as tipo_linea13_tel,
                    COALESCE(c.codigo_icc_linea13_tel, '') as codigo_icc_linea13_tel,
                    COALESCE(c.telefono_linea14_tel, '') as telefono_linea14_tel,
                    COALESCE(c.tarifa_linea14_tel, '') as tarifa_linea14_tel,
                    COALESCE(c.tipo_linea14_tel, '') as tipo_linea14_tel,
                    COALESCE(c.codigo_icc_linea14_tel, '') as codigo_icc_linea14_tel,
                    COALESCE(c.telefono_linea15_tel, '') as telefono_linea15_tel,
                    COALESCE(c.tarifa_linea15_tel, '') as tarifa_linea15_tel,
                    COALESCE(c.tipo_linea15_tel, '') as tipo_linea15_tel,
                    COALESCE(c.codigo_icc_linea15_tel, '') as codigo_icc_linea15_tel,
                    COALESCE(c.alta_nueva_linea_principal, 0) as alta_nueva_linea_principal,
                    COALESCE(c.alta_nueva_linea_principal_2, 0) as alta_nueva_linea_principal_2,
                    COALESCE(c.alta_nueva_linea1_tel, 0) as alta_nueva_linea1_tel,
                    COALESCE(c.alta_nueva_linea2_tel, 0) as alta_nueva_linea2_tel,
                    COALESCE(c.alta_nueva_linea3_tel, 0) as alta_nueva_linea3_tel,
                    COALESCE(c.alta_nueva_linea4_tel, 0) as alta_nueva_linea4_tel,
                    COALESCE(c.alta_nueva_linea5_tel, 0) as alta_nueva_linea5_tel,
                    COALESCE(c.alta_nueva_linea6_tel, 0) as alta_nueva_linea6_tel,
                    COALESCE(c.alta_nueva_linea7_tel, 0) as alta_nueva_linea7_tel,
                    COALESCE(c.alta_nueva_linea8_tel, 0) as alta_nueva_linea8_tel,
                    COALESCE(c.alta_nueva_linea9_tel, 0) as alta_nueva_linea9_tel,
                    COALESCE(c.alta_nueva_linea10_tel, 0) as alta_nueva_linea10_tel,
                    COALESCE(c.alta_nueva_linea11_tel, 0) as alta_nueva_linea11_tel,
                    COALESCE(c.alta_nueva_linea12_tel, 0) as alta_nueva_linea12_tel,
                    COALESCE(c.alta_nueva_linea13_tel, 0) as alta_nueva_linea13_tel,
                    COALESCE(c.alta_nueva_linea14_tel, 0) as alta_nueva_linea14_tel,
                    COALESCE(c.alta_nueva_linea15_tel, 0) as alta_nueva_linea15_tel,
                    COALESCE(c.nueva_icc_principal, 0) as nueva_icc_principal,
                    COALESCE(c.nueva_icc_principal_2, 0) as nueva_icc_principal_2,
                    COALESCE(c.nueva_icc_linea1_tel, 0) as nueva_icc_linea1_tel,
                    COALESCE(c.nueva_icc_linea2_tel, 0) as nueva_icc_linea2_tel,
                    COALESCE(c.nueva_icc_linea3_tel, 0) as nueva_icc_linea3_tel,
                    COALESCE(c.nueva_icc_linea4_tel, 0) as nueva_icc_linea4_tel,
                    COALESCE(c.nueva_icc_linea5_tel, 0) as nueva_icc_linea5_tel,
                    COALESCE(c.nueva_icc_linea6_tel, 0) as nueva_icc_linea6_tel,
                    COALESCE(c.nueva_icc_linea7_tel, 0) as nueva_icc_linea7_tel,
                    COALESCE(c.nueva_icc_linea8_tel, 0) as nueva_icc_linea8_tel,
                    COALESCE(c.nueva_icc_linea9_tel, 0) as nueva_icc_linea9_tel,
                    COALESCE(c.nueva_icc_linea10_tel, 0) as nueva_icc_linea10_tel,
                    COALESCE(c.nueva_icc_linea11_tel, 0) as nueva_icc_linea11_tel,
                    COALESCE(c.nueva_icc_linea12_tel, 0) as nueva_icc_linea12_tel,
                    COALESCE(c.nueva_icc_linea13_tel, 0) as nueva_icc_linea13_tel,
                    COALESCE(c.nueva_icc_linea14_tel, 0) as nueva_icc_linea14_tel,
                    COALESCE(c.nueva_icc_linea15_tel, 0) as nueva_icc_linea15_tel,
                    COALESCE(c.direccion, '') as direccion,
                    COALESCE(c.observaciones, '') as observaciones,
                    COALESCE(c.en_Tarifa, '') as en_Tarifa,
                    c.en_tarifa_id,
                    COALESCE(c.en_tarifa_gas, '') as en_tarifa_gas,
                    c.en_tarifa_gas_id,
                    c.servicio_gas_id,
                    COALESCE(c.en_servicios_gas, '') as en_servicios_gas,
                    COALESCE(c.en_CUPS, '') as en_CUPS,
                    COALESCE(c.en_Servicios, '') as en_Servicios,
                    COALESCE(c.en_IBAN, '') as en_IBAN,
                    COALESCE(c.observaciones_alarma, '') as observaciones_alarma,
                    COALESCE(c.observaciones_estado, '') as observaciones_estado,
                    COALESCE(c.telefono_segunda_residencia, '') as telefono_segunda_residencia,
                    COALESCE(c.direccion_segunda_residencia, '') as direccion_segunda_residencia,
                    COALESCE(c.tarifa_fibra_segunda_residencia, '') as tarifa_fibra_segunda_residencia,
                    COALESCE(c.cargado_en_plataforma, 0) as cargado_en_plataforma
                FROM contratos c
                LEFT JOIN usuarios u_comercial ON c.usuario_comercial_id = u_comercial.idusuarios AND c.id_empresa = u_comercial.id_empresa";
            
            var whereConditions = new List<string>();
            var parameters = new List<object>();
            
            // Filtrar por tipo
            if (!string.IsNullOrEmpty(tipo))
            {
                whereConditions.Add($"c.tipo = {{{parameters.Count}}}");
                parameters.Add(tipo);
            }
            
            // Filtrar por rol
            if (!string.IsNullOrEmpty(rolUsuario) && !string.IsNullOrEmpty(nombreUsuario))
            {
                if (rolUsuario == "Colaborador")
                {
                    whereConditions.Add($"u_comercial.username = {{{parameters.Count}}}");
                    parameters.Add(nombreUsuario);
                }
                else if (rolUsuario == "Gestor" && usuarioId.HasValue)
                {
                    // El gestor ve:
                    // 1. Sus propios contratos
                    // 2. Los contratos de sus colaboradores directos
                    // 3. Los contratos de su Jefe de Ventas (superior)
                    // 4. Los contratos de los colaboradores del Jefe de Ventas
                    
                    var nombresUsuarios = new List<string> { nombreUsuario };
                    
                    // Obtener colaboradores directos del gestor
                    var colaboradores = await context.Usuarios
                        .Where(u => u.GestorId == usuarioId.Value)
                        .Select(u => u.NombreUsuario)
                        .ToListAsync();
                    nombresUsuarios.AddRange(colaboradores);
                    
                    // Obtener el Jefe de Ventas del gestor (su superior)
                    var gestor = await context.Usuarios
                        .FirstOrDefaultAsync(u => u.Id == usuarioId.Value);
                    
                    if (gestor != null && gestor.JefeVentasId.HasValue)
                    {
                        // Obtener el Jefe de Ventas
                        var jefeVentas = await context.Usuarios
                            .FirstOrDefaultAsync(u => u.Id == gestor.JefeVentasId.Value);
                        
                        if (jefeVentas != null)
                        {
                            // Añadir el jefe de ventas
                            nombresUsuarios.Add(jefeVentas.NombreUsuario);
                            
                            // Obtener colaboradores directos del jefe de ventas
                            var colaboradoresJefe = await context.Usuarios
                                .Where(u => u.JefeVentasId == jefeVentas.Id && u.Rol == "Colaborador")
                                .Select(u => u.NombreUsuario)
                                .ToListAsync();
                            nombresUsuarios.AddRange(colaboradoresJefe);
                        }
                    }
                    
                    // Eliminar duplicados
                    nombresUsuarios = nombresUsuarios.Distinct().ToList();
                    
                    // Crear condición IN para múltiples usuarios
                    var inConditions = string.Join(" OR ", nombresUsuarios.Select((_, i) => $"u_comercial.username = {{{parameters.Count + i}}}"));
                    whereConditions.Add($"({inConditions})");
                    parameters.AddRange(nombresUsuarios);
                }
                else if (rolUsuario == "Jefe de ventas" && usuarioId.HasValue)
                {
                    // El jefe de ventas ve:
                    // 1. Sus propios contratos
                    // 2. Los contratos de sus colaboradores directos
                    // 3. Los contratos de sus gestores asignados
                    // 4. Los contratos de los colaboradores de esos gestores
                    
                    var nombresUsuarios = new List<string> { nombreUsuario };
                    
                    // Obtener colaboradores directos del jefe de ventas
                    var colaboradoresDirectos = await context.Usuarios
                        .Where(u => u.JefeVentasId == usuarioId.Value && u.Rol == "Colaborador")
                        .Select(u => u.NombreUsuario)
                        .ToListAsync();
                    nombresUsuarios.AddRange(colaboradoresDirectos);
                    
                    // Obtener gestores del jefe de ventas
                    var gestores = await context.Usuarios
                        .Where(u => u.JefeVentasId == usuarioId.Value && u.Rol == "Gestor")
                        .ToListAsync();
                    
                    foreach (var gestor in gestores)
                    {
                        // Añadir el gestor
                        nombresUsuarios.Add(gestor.NombreUsuario);
                        
                        // Añadir los colaboradores de este gestor
                        var colaboradoresGestor = await context.Usuarios
                            .Where(u => u.GestorId == gestor.Id)
                            .Select(u => u.NombreUsuario)
                            .ToListAsync();
                        nombresUsuarios.AddRange(colaboradoresGestor);
                    }
                    
                    // Crear condición IN para todos los usuarios
                    var inConditions = string.Join(" OR ", nombresUsuarios.Select((_, i) => $"u_comercial.username = {{{parameters.Count + i}}}"));
                    whereConditions.Add($"({inConditions})");
                    parameters.AddRange(nombresUsuarios);
                }
                else if (rolUsuario == "Director comercial" && usuarioId.HasValue)
                {
                    // El director comercial ve:
                    // 1. Sus propios contratos
                    // 2. Los contratos de sus jefes de ventas asignados
                    // 3. Los contratos de los colaboradores y gestores de esos jefes de ventas
                    // 4. Los contratos de sus gestores asignados directamente
                    // 5. Los contratos de los colaboradores de esos gestores
                    // 6. Los contratos de sus colaboradores asignados directamente
                    
                    var nombresUsuarios = new List<string> { nombreUsuario };
                    
                    // Obtener jefes de ventas del director comercial
                    var jefesVentas = await context.Usuarios
                        .Where(u => u.DirectorComercialId == usuarioId.Value && u.Rol == "Jefe de ventas")
                        .ToListAsync();
                    
                    foreach (var jefeVentas in jefesVentas)
                    {
                        // Añadir el jefe de ventas
                        nombresUsuarios.Add(jefeVentas.NombreUsuario);
                        
                        // Obtener colaboradores directos del jefe de ventas
                        var colaboradoresJefe = await context.Usuarios
                            .Where(u => u.JefeVentasId == jefeVentas.Id && u.Rol == "Colaborador")
                            .Select(u => u.NombreUsuario)
                            .ToListAsync();
                        nombresUsuarios.AddRange(colaboradoresJefe);
                        
                        // Obtener gestores del jefe de ventas
                        var gestoresJefe = await context.Usuarios
                            .Where(u => u.JefeVentasId == jefeVentas.Id && u.Rol == "Gestor")
                            .ToListAsync();
                        
                        foreach (var gestor in gestoresJefe)
                        {
                            // Añadir el gestor
                            nombresUsuarios.Add(gestor.NombreUsuario);
                            
                            // Añadir los colaboradores de este gestor
                            var colaboradoresGestor = await context.Usuarios
                                .Where(u => u.GestorId == gestor.Id)
                                .Select(u => u.NombreUsuario)
                                .ToListAsync();
                            nombresUsuarios.AddRange(colaboradoresGestor);
                        }
                    }
                    
                    // Obtener gestores asignados directamente al director comercial
                    var gestoresDirectos = await context.Usuarios
                        .Where(u => u.DirectorComercialId == usuarioId.Value && u.Rol == "Gestor")
                        .ToListAsync();
                    
                    foreach (var gestor in gestoresDirectos)
                    {
                        // Añadir el gestor
                        nombresUsuarios.Add(gestor.NombreUsuario);
                        
                        // Añadir los colaboradores de este gestor
                        var colaboradoresGestor = await context.Usuarios
                            .Where(u => u.GestorId == gestor.Id)
                            .Select(u => u.NombreUsuario)
                            .ToListAsync();
                        nombresUsuarios.AddRange(colaboradoresGestor);
                    }
                    
                    // Obtener colaboradores asignados directamente al director comercial
                    var colaboradoresDirectos = await context.Usuarios
                        .Where(u => u.DirectorComercialId == usuarioId.Value && u.Rol == "Colaborador")
                        .Select(u => u.NombreUsuario)
                        .ToListAsync();
                    nombresUsuarios.AddRange(colaboradoresDirectos);
                    
                    // Eliminar duplicados
                    nombresUsuarios = nombresUsuarios.Distinct().ToList();
                    
                    // Crear condición IN para todos los usuarios
                    var inConditions = string.Join(" OR ", nombresUsuarios.Select((_, i) => $"u_comercial.username = {{{parameters.Count + i}}}"));
                    whereConditions.Add($"({inConditions})");
                    parameters.AddRange(nombresUsuarios);
                }
                else if (Usuario.EsRolProveedor(rolUsuario))
                {
                    var usuario = await context.Usuarios.FirstOrDefaultAsync(u => u.NombreUsuario == nombreUsuario);
                    if (usuario != null && string.Equals(tipo, "telefonia", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(usuario.Comercializadora) ||
                            await context.UsuarioComercializadoras.AnyAsync(uc => uc.UsuarioId == usuario.Id))
                        {
                            whereConditions.Add("1 = 0");
                        }
                        else
                        {
                            var operadorasIds = await context.UsuarioOperadoras
                                .Where(uo => uo.UsuarioId == usuario.Id)
                                .Select(uo => uo.OperadoraId)
                                .ToListAsync();
                            if (operadorasIds.Count > 0)
                            {
                                var nombresOperadoras = await context.Operadoras
                                    .Where(o => operadorasIds.Contains(o.Id))
                                    .Select(o => o.Nombre)
                                    .ToListAsync();
                                if (nombresOperadoras.Count > 0)
                                {
                                    var operadorasConditions = string.Join(" OR ", nombresOperadoras.Select((_, i) => $"c.operadora_tel = {{{parameters.Count + i}}}"));
                                    whereConditions.Add($"({operadorasConditions})");
                                    parameters.AddRange(nombresOperadoras);
                                }
                                else
                                {
                                    whereConditions.Add("1 = 0");
                                }
                            }
                            else
                            {
                                whereConditions.Add("1 = 0");
                            }
                        }
                    }
                    else if (usuario != null && string.Equals(tipo, "alarma", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(usuario.Comercializadora) ||
                            await context.UsuarioComercializadoras.AnyAsync(uc => uc.UsuarioId == usuario.Id) ||
                            await context.UsuarioOperadoras.AnyAsync(uo => uo.UsuarioId == usuario.Id))
                        {
                            whereConditions.Add("1 = 0");
                        }
                        else
                        {
                            var empresasIds = await context.UsuarioEmpresasAlarmas
                                .Where(uea => uea.UsuarioId == usuario.Id)
                                .Select(uea => uea.EmpresaAlarmaId)
                                .ToListAsync();
                            if (empresasIds.Count > 0)
                            {
                                var nombresEmpresas = await context.EmpresasAlarmas
                                    .Where(e => empresasIds.Contains(e.Id))
                                    .Select(e => e.Nombre)
                                    .ToListAsync();
                                if (nombresEmpresas.Count > 0)
                                {
                                    var empresasConditions = string.Join(" OR ", nombresEmpresas.Select((_, i) => $"c.empresa_alarma = {{{parameters.Count + i}}}"));
                                    whereConditions.Add($"({empresasConditions})");
                                    parameters.AddRange(nombresEmpresas);
                                }
                                else
                                {
                                    whereConditions.Add("1 = 0");
                                }
                            }
                            else
                            {
                                whereConditions.Add("1 = 0");
                            }
                        }
                    }
                    else if (usuario != null && string.IsNullOrWhiteSpace(tipo))
                    {
                        if (!string.IsNullOrWhiteSpace(usuario.Comercializadora))
                        {
                            whereConditions.Add($"c.tipo = {{{parameters.Count}}}");
                            parameters.Add("energia");
                            whereConditions.Add($"c.en_Comercializadora = {{{parameters.Count}}}");
                            parameters.Add(usuario.Comercializadora);
                        }
                        else if (await context.UsuarioComercializadoras.AnyAsync(uc => uc.UsuarioId == usuario.Id))
                        {
                            var ids = await context.UsuarioComercializadoras
                                .Where(uc => uc.UsuarioId == usuario.Id)
                                .Select(uc => uc.ComercializadoraId)
                                .ToListAsync();
                            var nombres = await context.Comercializadoras
                                .Where(proveedor => ids.Contains(proveedor.Id))
                                .Select(proveedor => proveedor.Nombre)
                                .ToListAsync();
                            AgregarFiltroProveedor("energia", "c.en_Comercializadora", nombres, whereConditions, parameters);
                        }
                        else if (await context.UsuarioOperadoras.AnyAsync(uo => uo.UsuarioId == usuario.Id))
                        {
                            var ids = await context.UsuarioOperadoras
                                .Where(uo => uo.UsuarioId == usuario.Id)
                                .Select(uo => uo.OperadoraId)
                                .ToListAsync();
                            var nombres = await context.Operadoras
                                .Where(proveedor => ids.Contains(proveedor.Id))
                                .Select(proveedor => proveedor.Nombre)
                                .ToListAsync();
                            AgregarFiltroProveedor("telefonia", "c.operadora_tel", nombres, whereConditions, parameters);
                        }
                        else if (await context.UsuarioEmpresasAlarmas.AnyAsync(uea => uea.UsuarioId == usuario.Id))
                        {
                            var ids = await context.UsuarioEmpresasAlarmas
                                .Where(uea => uea.UsuarioId == usuario.Id)
                                .Select(uea => uea.EmpresaAlarmaId)
                                .ToListAsync();
                            var nombres = await context.EmpresasAlarmas
                                .Where(proveedor => ids.Contains(proveedor.Id))
                                .Select(proveedor => proveedor.Nombre)
                                .ToListAsync();
                            AgregarFiltroProveedor("alarma", "c.empresa_alarma", nombres, whereConditions, parameters);
                        }
                        else
                        {
                            whereConditions.Add("1 = 0");
                        }
                    }
                    else if (usuario != null && !string.IsNullOrEmpty(usuario.Comercializadora))
                    {
                        whereConditions.Add($"c.en_Comercializadora = {{{parameters.Count}}}");
                        parameters.Add(usuario.Comercializadora);
                    }
                    else
                    {
                        whereConditions.Add("1 = 0");
                    }
                }
                else if (rolUsuario == "Administrador")
                {
                    // Administrador ve TODOS los contratos sin restricción
                    // No agregar restricción de comercial
                }
                else if (rolUsuario == "Backoffice")
                {
                    // Backoffice ve TODOS los contratos sin restricción
                    // No agregar restricción de comercial
                }
            }
            
            if (whereConditions.Count > 0)
            {
                sql += " WHERE " + string.Join(" AND ", whereConditions);
            }
            
            sql += " ORDER BY COALESCE(c.fecha_modificacion, c.fecha_creacion, '1900-01-01') DESC";
            
            Console.WriteLine($"[DEBUG ContratoService] SQL Query: {sql}");
            Console.WriteLine($"[DEBUG ContratoService] Parámetros: {string.Join(", ", parameters)}");
            Console.WriteLine($"[DEBUG ContratoService] Condiciones WHERE: {whereConditions.Count}");
            
            var contratos = await context.Contratos
                .FromSqlRaw(sql, parameters.ToArray())
                .AsNoTracking()
                .ToListAsync();
            
            Console.WriteLine($"[DEBUG ContratoService] Contratos devueltos: {contratos.Count}");
            
            // Cargar los nombres de cliente para los que tengan IdCliente pero nombre_cliente vacío
            var idsClientes = contratos
                .Where(c => c.IdCliente.HasValue && string.IsNullOrEmpty(c.NombreCliente))
                .Select(c => c.IdCliente!.Value)
                .Distinct()
                .ToList();
            
            if (idsClientes.Any())
            {
                var clientes = await context.Clientes
                    .Where(c => idsClientes.Contains(c.Id))
                    .Select(c => new { c.Id, c.Nombre })
                    .ToListAsync();
                
                var diccionarioClientes = clientes.ToDictionary(c => c.Id, c => c.Nombre);
                
                foreach (var contrato in contratos.Where(c => c.IdCliente.HasValue && string.IsNullOrEmpty(c.NombreCliente)))
                {
                    if (diccionarioClientes.TryGetValue(contrato.IdCliente!.Value, out var nombreCliente))
                    {
                        contrato.NombreCliente = nombreCliente;
                    }
                }
            }
            
            return contratos;
        }

        private static void AgregarFiltroProveedor(string tipo, string columna, List<string> proveedores, List<string> condiciones, List<object> parametros)
        {
            if (proveedores.Count == 0)
            {
                condiciones.Add("1 = 0");
                return;
            }

            var tipoParametro = parametros.Count;
            condiciones.Add($"c.tipo = {{{tipoParametro}}}");
            parametros.Add(tipo);

            var proveedoresConditions = string.Join(" OR ", proveedores.Select((_, i) => $"{columna} = {{{parametros.Count + i}}}"));
            condiciones.Add($"({proveedoresConditions})");
            parametros.AddRange(proveedores);
        }

        public async Task<Contrato?> ObtenerPorIdAsync(int id)
        {
            await using var context = _dbContextProvider.CreateDbContext();
            
            // Cargar el contrato de forma raw y luego manejar nulls en memoria
            var query = context.Contratos.Where(c => c.Id == id);
            var contratos = await query.ToListAsync();
            
            if (!contratos.Any())
                return null;
            
            var contrato = contratos.First();
            
            // Log temporal para depuración
            Console.WriteLine($"[DEBUG] Contrato ID {contrato.Id} cargado - IdContratoExterno: '{contrato.IdContratoExterno}' (es null: {contrato.IdContratoExterno == null})");
            Console.WriteLine($"[DEBUG] ConsumoAnual (Luz): {contrato.ConsumoAnual}");
            Console.WriteLine($"[DEBUG] ConsumoAnualGas: {contrato.ConsumoAnualGas}");
            
            // DEBUG ALTA NUEVA - Verificar valores leídos de la BD
            Console.WriteLine($"[LECTURA BD] AltaNuevaLineaPrincipal: {contrato.AltaNuevaLineaPrincipal}");
            Console.WriteLine($"[LECTURA BD] AltaNuevaLineaPrincipal2: {contrato.AltaNuevaLineaPrincipal2}");
            Console.WriteLine($"[LECTURA BD] AltaNuevaLinea1Tel: {contrato.AltaNuevaLinea1Tel}");
            Console.WriteLine($"[LECTURA BD] AltaNuevaLinea2Tel: {contrato.AltaNuevaLinea2Tel}");
            Console.WriteLine($"[LECTURA BD] AltaNuevaLinea3Tel: {contrato.AltaNuevaLinea3Tel}");
            
            // Normalizar todos los campos string NULL a cadena vacía
            contrato.IdContratoExterno ??= string.Empty;
            contrato.Tipo ??= string.Empty;
            contrato.Estado ??= string.Empty;
            contrato.Comercial ??= string.Empty;
            contrato.NombreCliente ??= string.Empty;
            contrato.Dni ??= string.Empty;
            contrato.Direccion ??= string.Empty;
            contrato.Iban ??= string.Empty;
            contrato.EstadoServicio ??= string.Empty;
            contrato.EnComercializadora ??= string.Empty;
            contrato.EnTarifa ??= string.Empty;
            contrato.EnCups ??= string.Empty;
            contrato.EnCupsGas ??= string.Empty;
            contrato.EnServicios ??= string.Empty;
            contrato.EnIban ??= string.Empty;
            contrato.TipoOperacion ??= string.Empty;
            contrato.OperadoraTel ??= string.Empty;
            contrato.TarifaTel ??= string.Empty;
            contrato.TipoTarifaTel ??= string.Empty;
            contrato.FijoTel ??= string.Empty;
            contrato.LineaMovilPrincipal ??= string.Empty;
            contrato.TipoLineaMovilPrincipal ??= string.Empty;
            contrato.CodigoIccPrincipal ??= string.Empty;
            contrato.TelefonoLinea1Tel ??= string.Empty;
            contrato.TarifaLinea1Tel ??= string.Empty;
            contrato.TipoLinea1Tel ??= string.Empty;
            contrato.CodigoIccLinea1Tel ??= string.Empty;
            contrato.TelefonoLinea2Tel ??= string.Empty;
            contrato.TarifaLinea2Tel ??= string.Empty;
            contrato.TipoLinea2Tel ??= string.Empty;
            contrato.CodigoIccLinea2Tel ??= string.Empty;
            contrato.TelefonoLinea3Tel ??= string.Empty;
            contrato.TarifaLinea3Tel ??= string.Empty;
            contrato.TipoLinea3Tel ??= string.Empty;
            contrato.CodigoIccLinea3Tel ??= string.Empty;
            contrato.TelefonoLinea4Tel ??= string.Empty;
            contrato.TarifaLinea4Tel ??= string.Empty;
            contrato.TipoLinea4Tel ??= string.Empty;
            contrato.CodigoIccLinea4Tel ??= string.Empty;
            contrato.TelefonoLinea5Tel ??= string.Empty;
            contrato.TarifaLinea5Tel ??= string.Empty;
            contrato.TipoLinea5Tel ??= string.Empty;
            contrato.CodigoIccLinea5Tel ??= string.Empty;
            contrato.HorarioInstalacionTel ??= string.Empty;
            contrato.Contratar ??= string.Empty;
            contrato.Tv ??= string.Empty;
            contrato.TipoAlarma ??= string.Empty;
            contrato.SubtipoInmueble ??= string.Empty;
            contrato.CompaniaAnterior ??= string.Empty;
            contrato.NumeroContratoAnterior ??= string.Empty;
            contrato.KitAlarma ??= string.Empty;
            contrato.OpcionalesAlarma ??= string.Empty;
            contrato.CampanaAlarma ??= string.Empty;
            contrato.EmpresaAlarma ??= string.Empty;
            contrato.DireccionInstalacionAlarma ??= string.Empty;
            contrato.NumeroInstalacion ??= string.Empty;
            contrato.EscaleraInstalacion ??= string.Empty;
            contrato.PisoInstalacion ??= string.Empty;
            contrato.PuertaInstalacion ??= string.Empty;
            contrato.CodigoPostalInstalacion ??= string.Empty;
            contrato.ProvinciaInstalacion ??= string.Empty;
            contrato.LocalidadInstalacion ??= string.Empty;
            contrato.AclaradorInstalacion ??= string.Empty;
            contrato.ObservacionesAlarma ??= string.Empty;
            contrato.ObservacionesEstado ??= string.Empty;
            contrato.TitularIbanDni ??= string.Empty;
            contrato.TitularIbanNombre ??= string.Empty;
            contrato.TitularIbanNumero ??= string.Empty;
            contrato.PdfContratoUrl ??= string.Empty;
            
            return contrato;
        }

        public async Task<bool> CambiarEstadoAsync(CambioEstadoContrato cambio, string estado)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(estado);
            var error = cambio.Validar(estado);
            if (error != null) throw new ArgumentException(error, nameof(cambio));

            var contrato = await ObtenerPorIdAsync(cambio.ContratoId);
            if (contrato == null) return false;

            contrato.Estado = estado;
            if (estado == "Activo")
                contrato.FechaActivo = cambio.FechaActivacion;
            else if (estado == "Baja")
                contrato.FechaBaja = cambio.FechaBaja;
            else if (estado == "Act/Facturable")
                contrato.Comision = cambio.Comision;

            return await ActualizarAsync(contrato, omitirCalculoComision: estado == "Act/Facturable");
        }

        public async Task<bool> ActualizarAsync(Contrato contrato, bool omitirCalculoComision = false)
        {
            try
            {
                await using var context = _dbContextProvider.CreateDbContext();
                await using var transaccion = context.Database.IsRelational()
                    ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
                    : null;
                // Obtener el contrato existente
                var contratoExistente = await context.Contratos.FindAsync(contrato.Id);
                if (contratoExistente == null) return false;

                await AplicarRenovacionAsync(context, contrato, contratoExistente);

                contrato.HistoricoLiquidacionId = contratoExistente.HistoricoLiquidacionId;
                if (contratoExistente.Estado == "Baja" && contrato.Estado != "Baja" &&
                    await context.Decomisiones.AnyAsync(d => d.ContratoId == contrato.Id && d.Estado != "Cancelada"))
                    throw new BajaLiquidacionException("El contrato tiene decomisiones registradas. Revísenlas antes de cambiar su estado de Baja.");

                if (contrato.Estado == "Baja" && contratoExistente.Estado != "Baja")
                {
                    await GestionBajaLiquidacion.AplicarAsync(context, contratoExistente, contrato);
                    contrato.Comision = contratoExistente.Comision;
                }

                // Preservar la fecha de creación original
                var fechaCreacionOriginal = contratoExistente.FechaCreacion;
                
                // Actualizar fecha de modificación
                contrato.FechaModificacion = DateTime.Now;
                contrato.FechaCreacion = fechaCreacionOriginal;

                // Calcular comisión basada en el porcentaje del usuario
                // SOLO si no se solicita omitir el cálculo (ej: cuando se edita desde liquidaciones)
                if (!omitirCalculoComision && contrato.Estado != "Baja")
                {
                    await CalcularYAsignarComisionAsync(contrato, context);
                }
                else
                {
                    Console.WriteLine($"[ContratoService] Actualizando contrato {contrato.Id} SIN recalcular comisión (comisión manual: {contrato.Comision}€)");
                }
                if (contrato.EsRenovacion && contrato.RenovacionComisionable == false)
                    contrato.Comision = 0;

                // Log para depuración detallada
                Console.WriteLine($"=== ACTUALIZANDO CONTRATO {contrato.Id} ===");
                Console.WriteLine($"NumeroInstalacion: '{contrato.NumeroInstalacion}'");
                Console.WriteLine($"EscaleraInstalacion: '{contrato.EscaleraInstalacion}'");
                Console.WriteLine($"PisoInstalacion: '{contrato.PisoInstalacion}'");
                Console.WriteLine($"PuertaInstalacion: '{contrato.PuertaInstalacion}'");
                Console.WriteLine($"CodigoPostalInstalacion: '{contrato.CodigoPostalInstalacion}'");
                Console.WriteLine($"ProvinciaInstalacion: '{contrato.ProvinciaInstalacion}'");
                Console.WriteLine($"LocalidadInstalacion: '{contrato.LocalidadInstalacion}'");
                Console.WriteLine($"AclaradorInstalacion: '{contrato.AclaradorInstalacion}'");
                Console.WriteLine($"FechaPermanenciaAnterior: {contrato.FechaPermanenciaAnterior}");
                Console.WriteLine($"ConsumoAnual (Luz): {contrato.ConsumoAnual}");
                Console.WriteLine($"ConsumoAnualGas: {contrato.ConsumoAnualGas}");
                Console.WriteLine($"[ALTA NUEVA] LineaPrincipal: {contrato.AltaNuevaLineaPrincipal}");
                Console.WriteLine($"[ALTA NUEVA] LineaPrincipal2: {contrato.AltaNuevaLineaPrincipal2}");
                Console.WriteLine($"[ALTA NUEVA] Linea1Tel: {contrato.AltaNuevaLinea1Tel}");
                Console.WriteLine($"[ALTA NUEVA] Linea2Tel: {contrato.AltaNuevaLinea2Tel}");
                Console.WriteLine($"[ALTA NUEVA] Linea3Tel: {contrato.AltaNuevaLinea3Tel}");

                // Actualizar todas las propiedades
                context.Entry(contratoExistente).CurrentValues.SetValues(contrato);
                
                Console.WriteLine($"[VERIFICACIÓN POST-SetValues] AltaNuevaLineaPrincipal: {contratoExistente.AltaNuevaLineaPrincipal}");
                Console.WriteLine($"[VERIFICACIÓN POST-SetValues] AltaNuevaLineaPrincipal2: {contratoExistente.AltaNuevaLineaPrincipal2}");
                Console.WriteLine($"[VERIFICACIÓN POST-SetValues] AltaNuevaLinea1Tel: {contratoExistente.AltaNuevaLinea1Tel}");
                
                await context.SaveChangesAsync();
                if (transaccion != null) await transaccion.CommitAsync();
                
                Console.WriteLine("Contrato actualizado exitosamente");
                return true;
            }
            catch (BajaLiquidacionException)
            {
                throw;
            }
            catch (ValidationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error al actualizar contrato: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
                return false;
            }
        }

        public async Task<bool> CrearAsync(Contrato contrato)
        {
            if (contrato.EsRenovacion || contrato.ContratoOrigenId.HasValue)
                throw new ValidationException("Usa Renovaciones para crear un contrato vinculado al anterior.");
            try
            {
                await using var context = _dbContextProvider.CreateDbContext();
                var ahora = DateTime.Now;
                contrato.FechaCreacion = ahora;
                contrato.FechaModificacion = ahora;

                // Calcular comisión basada en el porcentaje del usuario
                await CalcularYAsignarComisionAsync(contrato, context);
                
                // Log para depuración detallada
                Console.WriteLine($"=== CREANDO NUEVO CONTRATO ===");
                Console.WriteLine($"NumeroInstalacion: '{contrato.NumeroInstalacion}'");
                Console.WriteLine($"EscaleraInstalacion: '{contrato.EscaleraInstalacion}'");
                Console.WriteLine($"PisoInstalacion: '{contrato.PisoInstalacion}'");
                Console.WriteLine($"PuertaInstalacion: '{contrato.PuertaInstalacion}'");
                Console.WriteLine($"CodigoPostalInstalacion: '{contrato.CodigoPostalInstalacion}'");
                Console.WriteLine($"ProvinciaInstalacion: '{contrato.ProvinciaInstalacion}'");
                Console.WriteLine($"LocalidadInstalacion: '{contrato.LocalidadInstalacion}'");
                Console.WriteLine($"AclaradorInstalacion: '{contrato.AclaradorInstalacion}'");
                Console.WriteLine($"FechaPermanenciaAnterior: {contrato.FechaPermanenciaAnterior}");
                Console.WriteLine($"ConsumoAnual (Luz): {contrato.ConsumoAnual}");
                Console.WriteLine($"ConsumoAnualGas: {contrato.ConsumoAnualGas}");
                Console.WriteLine($"[ALTA NUEVA] LineaPrincipal: {contrato.AltaNuevaLineaPrincipal}");
                Console.WriteLine($"[ALTA NUEVA] LineaPrincipal2: {contrato.AltaNuevaLineaPrincipal2}");
                Console.WriteLine($"[ALTA NUEVA] Linea1Tel: {contrato.AltaNuevaLinea1Tel}");
                Console.WriteLine($"[ALTA NUEVA] Linea2Tel: {contrato.AltaNuevaLinea2Tel}");
                Console.WriteLine($"[ALTA NUEVA] Linea3Tel: {contrato.AltaNuevaLinea3Tel}");
                
                await context.Contratos.AddAsync(contrato);
                await context.SaveChangesAsync();
                
                Console.WriteLine($"Contrato creado con ID: {contrato.Id}");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error al crear contrato: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner Exception: {ex.InnerException.Message}");
                    Console.WriteLine($"Stack Trace: {ex.InnerException.StackTrace}");
                }
                return false;
            }
        }

        internal static async Task AplicarRenovacionAsync(ApplicationDbContext context, Contrato contrato, Contrato existente)
        {
            contrato.EsRenovacion = existente.EsRenovacion;
            contrato.ContratoOrigenId = existente.ContratoOrigenId;
            contrato.NumeroRenovacion = existente.NumeroRenovacion;
            contrato.RenovadoPorId = existente.RenovadoPorId;
            contrato.RenovacionDescartada = existente.RenovacionDescartada;
            contrato.RenovacionDescartadaMotivo = existente.RenovacionDescartadaMotivo;
            contrato.RenovacionDescartadaPor = existente.RenovacionDescartadaPor;
            contrato.RenovacionDescartadaFecha = existente.RenovacionDescartadaFecha;
            if (!contrato.EsRenovacion) return;
            var origen = await context.Contratos.SingleOrDefaultAsync(c => c.Id == contrato.ContratoOrigenId)
                ?? throw new ValidationException("No se encuentra el contrato de origen de la renovación.");
            contrato.RenovacionComisionable = !string.Equals(origen.EnComercializadora?.Trim(),
                contrato.EnComercializadora?.Trim(), StringComparison.OrdinalIgnoreCase);
            if (contrato.RenovacionComisionable == false) contrato.Comision = 0;
            var config = await RenovacionesService.ConfiguracionAsync(context);
            var documentacion = await RenovacionesService.DocumentacionAsync(context, contrato);
            if (RenovacionesReglas.ContieneEstado(config.EstadosVisibles, contrato.Estado) &&
                !RenovacionesReglas.ContieneEstado(config.EstadosVisibles, existente.Estado) && documentacion.Pendientes.Count > 0)
                throw new DocumentacionRenovacionException("Completa la documentación de la renovación antes de activarla: " +
                    string.Join(", ", documentacion.Pendientes) + ".");
            var referencias = await context.FicherosContratos.Where(f => f.IdContrato == contrato.Id && f.TipoFichero == "DNI").ToListAsync();
            context.FicherosContratos.RemoveRange(referencias.Where(f => f.FicheroClienteId != documentacion.DniVigente?.Id));
            if (documentacion.DniVigente is { } dni && !referencias.Any(f => f.FicheroClienteId == dni.Id))
                context.FicherosContratos.Add(new FicheroContrato
                {
                    IdContrato = contrato.Id, TipoFichero = "DNI", NombreFichero = dni.NombreArchivo,
                    FicheroClienteId = dni.Id, NifDocumento = dni.NifDocumento,
                    FechaValidez = dni.FechaValidez, ValidezPermanente = dni.ValidezPermanente
                });
            if (RenovacionesReglas.ContieneEstado(config.EstadosRenovadoFallido, contrato.Estado))
            {
                if (origen.RenovadoPorId == contrato.Id)
                {
                    origen.RenovadoPorId = null;
                    context.HistoricoCambiosContratos.Add(RenovacionesService.Historial(origen.Id,
                        $"Renovación {contrato.CodigoContrato} fallida: {contrato.Estado}", "Sistema"));
                }
            }
            else if (origen.RenovadoPorId != contrato.Id)
            {
                if (origen.RenovadoPorId.HasValue)
                    throw new ValidationException("El original ya tiene otra renovación vigente.");
                origen.RenovadoPorId = contrato.Id;
            }
        }

        /// <summary>
        /// Calcula y asigna la comisión del contrato basándose en:
        /// 1. La comisión base de la tarifa
        /// 2. El porcentaje del usuario configurado para ese proveedor
        /// Fórmula: comision = comisionBaseTarifa * (porcentajeUsuario / 100)
        /// </summary>
        internal async Task CalcularYAsignarComisionAsync(Contrato contrato, ApplicationDbContext context)
        {
            if (contrato.EsRenovacion && contrato.RenovacionComisionable == false)
            {
                contrato.Comision = 0;
                return;
            }
            // Si no hay usuario asignado, no podemos calcular la comisión
            if (!contrato.UsuarioComercializadoraId.HasValue)
            {
                Console.WriteLine($"[ContratoService] Contrato sin usuario asignado, no se calcula comisión");
                return;
            }

            var usuarioId = contrato.UsuarioComercializadoraId.Value;
            
            // Obtener comisión base de la tarifa
            decimal comisionBase = 0;
            int? proveedorId = null;
            string? tipoProveedor = null;

            switch (contrato.Tipo?.ToLower())
            {
                case "energia":
                case "energía":
                    tipoProveedor = "comercializadora";

                    // La comisión es la suma de la tarifa de luz y la de gas
                    if (contrato.EnTarifaId.HasValue)
                    {
                        var tarifaLuz = await context.TarifasLuz.FindAsync(contrato.EnTarifaId.Value);
                        comisionBase += tarifaLuz?.Comision ?? 0;
                    }
                    else if (!string.IsNullOrWhiteSpace(contrato.EnTarifa) && !string.IsNullOrWhiteSpace(contrato.EnComercializadora))
                    {
                        var tarifaLuz = await context.TarifasLuz
                            .Where(t => t.Nombre == contrato.EnTarifa && t.Empresa == contrato.EnComercializadora)
                            .FirstOrDefaultAsync();
                        comisionBase += tarifaLuz?.Comision ?? 0;
                    }

                    if (contrato.EnTarifaGasId.HasValue)
                    {
                        var tarifaGas = await context.TarifasGas.FindAsync(contrato.EnTarifaGasId.Value);
                        comisionBase += tarifaGas?.Comision ?? 0;
                    }
                    else if (!string.IsNullOrWhiteSpace(contrato.EnTarifaGas) && !string.IsNullOrWhiteSpace(contrato.EnComercializadora))
                    {
                        var tarifaGas = await context.TarifasGas
                            .Where(t => t.Nombre == contrato.EnTarifaGas && t.Empresa == contrato.EnComercializadora)
                            .FirstOrDefaultAsync();
                        comisionBase += tarifaGas?.Comision ?? 0;
                    }
                    
                    // Obtener ID del proveedor
                    if (!string.IsNullOrWhiteSpace(contrato.EnComercializadora))
                    {
                        var comercializadora = await context.Comercializadoras
                            .Where(c => c.Nombre == contrato.EnComercializadora)
                            .FirstOrDefaultAsync();
                        proveedorId = comercializadora?.Id;
                    }
                    break;

                case "telefonia":
                case "telefonía":
                    tipoProveedor = "operadora";
                    
                    // Buscar tarifa por ID
                    if (contrato.TarifaTelId.HasValue)
                    {
                        var tarifa = await context.TarifasTelefonia.FindAsync(contrato.TarifaTelId.Value);
                        comisionBase = tarifa?.ComisionNew ?? 0;
                    }
                    
                    // Obtener ID del proveedor
                    if (!string.IsNullOrWhiteSpace(contrato.OperadoraTel))
                    {
                        var operadora = await context.Operadoras
                            .Where(o => o.Nombre == contrato.OperadoraTel)
                            .FirstOrDefaultAsync();
                        proveedorId = operadora?.Id;
                    }
                    break;

                case "alarma":
                case "alarmas":
                    tipoProveedor = "empresa_alarma";
                    
                    // Buscar tarifa por ID
                    if (contrato.KitAlarmaId.HasValue)
                    {
                        var tarifa = await context.TarifasAlarmas.FindAsync(contrato.KitAlarmaId.Value);
                        comisionBase = tarifa?.Comision ?? 0;
                    }
                    // Si no tiene ID, buscar por nombre
                    else if (!string.IsNullOrWhiteSpace(contrato.KitAlarma) && !string.IsNullOrWhiteSpace(contrato.EmpresaAlarma))
                    {
                        var tarifa = await context.TarifasAlarmas
                            .Where(t => t.NombreTarifa == contrato.KitAlarma && t.Empresa == contrato.EmpresaAlarma)
                            .FirstOrDefaultAsync();
                        comisionBase = tarifa?.Comision ?? 0;
                    }
                    
                    // Obtener ID del proveedor
                    if (!string.IsNullOrWhiteSpace(contrato.EmpresaAlarma))
                    {
                        var empresaAlarma = await context.EmpresasAlarmas
                            .Where(e => e.Nombre == contrato.EmpresaAlarma)
                            .FirstOrDefaultAsync();
                        proveedorId = empresaAlarma?.Id;
                    }
                    break;
            }

            if (comisionBase == 0)
            {
                Console.WriteLine($"[ContratoService] No se encontró comisión base para el contrato, usando comisión actual: {contrato.Comision}");
                return;
            }

            if (!proveedorId.HasValue)
            {
                Console.WriteLine($"[ContratoService] No se pudo determinar el proveedor, usando comisión base de la tarifa: {comisionBase}");
                contrato.Comision = comisionBase;
                return;
            }

            // Buscar el porcentaje configurado del usuario para este proveedor
            var comisionUsuario = await context.UsuarioComisionesProveedores
                .Where(c => c.UsuarioId == usuarioId 
                    && c.TipoProveedor == tipoProveedor 
                    && c.ProveedorId == proveedorId.Value)
                .FirstOrDefaultAsync();

            decimal porcentajeUsuario = comisionUsuario?.PorcentajeComision ?? 100m; // Si no hay configuración, usar 100%

            // Calcular comisión final
            decimal comisionCalculada = Math.Round(comisionBase * (porcentajeUsuario / 100), 2);

            Console.WriteLine($"[ContratoService] Cálculo de comisión:");
            Console.WriteLine($"  - Tipo: {contrato.Tipo}");
            Console.WriteLine($"  - Proveedor: {tipoProveedor} (ID: {proveedorId})");
            Console.WriteLine($"  - Comisión base tarifa: {comisionBase}€");
            Console.WriteLine($"  - Porcentaje usuario: {porcentajeUsuario}%");
            Console.WriteLine($"  - Comisión calculada: {comisionCalculada}€");
            Console.WriteLine($"  - Comisión anterior: {contrato.Comision}€");

            contrato.Comision = comisionCalculada;
        }

        public async Task<bool> EliminarAsync(int id)
        {
            try
            {
                await using var context = _dbContextProvider.CreateDbContext();
                var contrato = await context.Contratos.FindAsync(id);
                if (contrato == null) return false;

                context.Contratos.Remove(contrato);
                await context.SaveChangesAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<List<string>> ObtenerComercialesAsync()
        {
            await using var context = _dbContextProvider.CreateDbContext();
            return await context.Usuarios
                .Where(u => !string.IsNullOrEmpty(u.NombreUsuario))
                .Select(u => u.NombreUsuario)
                .Distinct()
                .OrderBy(u => u)
                .ToListAsync();
        }

        public async Task<List<string>> ObtenerComercializadorasAsync()
        {
            await using var context = _dbContextProvider.CreateDbContext();
            return await context.Contratos
                .Where(c => !string.IsNullOrEmpty(c.EnComercializadora))
                .Select(c => c.EnComercializadora!)
                .Distinct()
                .OrderBy(c => c)
                .ToListAsync();
        }

        public async Task<List<string>> ObtenerOperadorasAsync()
        {
            await using var context = _dbContextProvider.CreateDbContext();
            return await context.Contratos
                .Where(c => !string.IsNullOrEmpty(c.OperadoraTel))
                .Select(c => c.OperadoraTel!)
                .Distinct()
                .OrderBy(o => o)
                .ToListAsync();
        }

        public static string ObtenerComercializadoraParaVisualizacion(string? comercializadora)
        {
            if (string.IsNullOrWhiteSpace(comercializadora))
                return string.Empty;

            var valor = comercializadora.Trim();
            
            // Mostrar "Iberdrola" para e-iberdrola y a-iberdrola
            if (valor.Equals("e-iberdrola", StringComparison.OrdinalIgnoreCase) ||
                valor.Equals("a-iberdrola", StringComparison.OrdinalIgnoreCase))
            {
                return "Iberdrola";
            }

            return valor;
        }

        /// <summary>
        /// Da de baja un contrato y verifica si requiere decomisión por baja anticipada
        /// </summary>
        /// <param name="contratoId">ID del contrato a dar de baja</param>
        /// <param name="comisionService">Servicio de comisiones para verificar penalizaciones</param>
        /// <param name="usuarioActualId">ID del usuario que realiza la baja</param>
        /// <param name="fechaBaja">Fecha de baja (opcional, por defecto hoy)</param>
        /// <param name="observaciones">Observaciones sobre la baja</param>
        /// <returns>(éxito, decomisión creada si aplica)</returns>
        public async Task<(bool exito, Decomision? decomision)> DarDeBajaContratoAsync(
            int contratoId,
            ComisionService comisionService,
            int? usuarioActualId = null,
            DateTime? fechaBaja = null,
            string? observaciones = null)
        {
            var contrato = await ObtenerPorIdAsync(contratoId);
            if (contrato == null)
                return (false, null);

            contrato.Estado = "Baja";
            contrato.FechaBaja = fechaBaja ?? DateTime.Now;
            contrato.ObservacionesEstado = observaciones;
            if (!await ActualizarAsync(contrato, omitirCalculoComision: true))
                return (false, null);
            await using var context = _dbContextProvider.CreateDbContext();
            var decomision = await context.Decomisiones
                .Where(d => d.ContratoId == contratoId && d.Estado == "Pendiente")
                .OrderByDescending(d => d.Id).FirstOrDefaultAsync();
            return (true, decomision);
        }

        /// <summary>
        /// Verifica si un contrato puede darse de baja sin penalización
        /// </summary>
        public async Task<(bool puedeRechazar, int? diasPendientes, decimal? importePenalizacion)> 
            VerificarPenalizacionBajaAsync(int contratoId, ComisionService comisionService)
        {
            await using var context = _dbContextProvider.CreateDbContext();

            Console.WriteLine($"[DEBUG ContratoService] Verificando penalización de baja para contrato {contratoId}");

            var contrato = await context.Contratos.FindAsync(contratoId);
            if (contrato == null)
            {
                Console.WriteLine($"[DEBUG] Contrato no encontrado");
                return (false, null, null);
            }

            Console.WriteLine($"[DEBUG] Contrato encontrado: Tipo={contrato.Tipo}, EnTarifaId={contrato.EnTarifaId}, EnTarifa={contrato.EnTarifa}, FechaActivo={contrato.FechaActivo?.ToString("yyyy-MM-dd")}");

            var (requierePenalizacion, diasPenalizacion, tipoPenalizacion) = 
                await comisionService.VerificarPenalizacionAsync(contrato);

            Console.WriteLine($"[DEBUG] Resultado VerificarPenalizacionAsync: requiere={requierePenalizacion}, dias={diasPenalizacion}, tipo={tipoPenalizacion}");

            if (!requierePenalizacion || !diasPenalizacion.HasValue)
            {
                Console.WriteLine($"[DEBUG] Sin penalización requerida o dias no definidos - puedeRechazar=true");
                return (true, 0, 0);
            }

            // Usar FechaActivo (cuando pasó a estado Activo) en lugar de FechaAlta
            var fechaActivacion = contrato.FechaActivo ?? DateTime.Now.AddDays(-diasPenalizacion.Value - 1);
            var diasActivo = (DateTime.Now - fechaActivacion).Days;
            var diasPendientes = Math.Max(0, diasPenalizacion.Value - diasActivo);

            Console.WriteLine($"[DEBUG] Cálculo días: fechaActivacion={fechaActivacion:yyyy-MM-dd}, diasActivo={diasActivo}, diasRequeridos={diasPenalizacion}, diasPendientes={diasPendientes}");

            decimal importePenalizacion;
            var comisionOriginal = contrato.Comision ?? 0;

            if (tipoPenalizacion == "Proporcional")
            {
                importePenalizacion = Math.Round((comisionOriginal * diasPendientes) / diasPenalizacion.Value, 2);
                Console.WriteLine($"[DEBUG] Penalización Proporcional: comision={comisionOriginal}, importe={importePenalizacion}");
            }
            else
            {
                importePenalizacion = comisionOriginal;
                Console.WriteLine($"[DEBUG] Penalización Total: comision={comisionOriginal}, importe={importePenalizacion}");
            }

            Console.WriteLine($"[DEBUG] Retornando: puedeRechazar=false, diasPendientes={diasPendientes}, importePenalizacion={importePenalizacion}");

            return (false, diasPendientes, importePenalizacion);
        }

        /// <summary>
        /// Recalcula las comisiones de todos los contratos con una tarifa específica
        /// que estén en estados válidos para actualización
        /// </summary>
        /// <param name="tarifaId">ID de la tarifa</param>
        /// <param name="tipoTarifa">Tipo: "Energia", "Telefonia" o "Alarma"</param>
        /// <param name="nuevaComision">Nueva comisión de la tarifa</param>
        /// <param name="usuarioService">Servicio de usuarios para obtener porcentajes</param>
        /// <param name="comisionService">Servicio de comisiones para obtener configuración específica</param>
        /// <returns>Número de contratos actualizados</returns>
        public async Task<int> RecalcularComisionesPorTarifaAsync(
            int tarifaId, 
            string tipoTarifa, 
            decimal nuevaComision,
            UsuarioService usuarioService,
            ComisionService comisionService)
        {
            await using var context = _dbContextProvider.CreateDbContext();
            
            // Estados en los que se debe recalcular la comisión
            var estadosValidos = new List<string>
            {
                "Pte Carga",
                "Solicitado",
                "Pte Firma",
                "En incidencia",
                "Pte Documentación",
                "Pte Validación",
                "En Curso",
                "En Activación",
                "En tramitación",
                "Activo",
                "Act/Facturable"
            };

            // Obtener el nombre de la tarifa para buscar también por nombre
            string? nombreTarifa = null;
            
            switch (tipoTarifa)
            {
                case "Energia":
                    var tarifaEnergia = await context.TarifasEnergia.FindAsync(tarifaId);
                    nombreTarifa = tarifaEnergia?.Nombre;
                    break;
                case "Telefonia":
                    var tarifaTelefonia = await context.TarifasTelefonia.FindAsync(tarifaId);
                    nombreTarifa = tarifaTelefonia?.Tarifa;
                    break;
                case "Alarma":
                    var tarifaAlarma = await context.TarifasAlarmas.FindAsync(tarifaId);
                    nombreTarifa = tarifaAlarma?.NombreTarifa;
                    break;
            }

            // Buscar contratos según el tipo de tarifa (por ID o por nombre)
            List<Contrato> contratos;
            
            switch (tipoTarifa)
            {
                case "Energia":
                    contratos = await context.Contratos
                        .Where(c => estadosValidos.Contains(c.Estado) && 
                               (c.EnTarifaId == tarifaId || 
                                (!string.IsNullOrEmpty(nombreTarifa) && c.EnTarifa == nombreTarifa)))
                        .ToListAsync();
                    break;
                    
                case "Telefonia":
                    contratos = await context.Contratos
                        .Where(c => estadosValidos.Contains(c.Estado) && 
                               (c.TarifaTelId == tarifaId || 
                                (!string.IsNullOrEmpty(nombreTarifa) && c.TarifaTel == nombreTarifa)))
                        .ToListAsync();
                    break;
                    
                case "Alarma":
                    contratos = await context.Contratos
                        .Where(c => estadosValidos.Contains(c.Estado) && 
                               (c.KitAlarmaId == tarifaId || 
                                (!string.IsNullOrEmpty(nombreTarifa) && c.KitAlarma == nombreTarifa)))
                        .ToListAsync();
                    break;
                    
                default:
                    return 0;
            }

            int contratosActualizados = 0;

            foreach (var contrato in contratos)
            {
                if (contrato.EsRenovacion && contrato.RenovacionComisionable == false)
                {
                    contrato.Comision = 0;
                    continue;
                }
                decimal comisionFinal = nuevaComision;

                // Intentar obtener el usuario: primero por ID, luego por nombre del comercial
                Usuario? usuario = null;
                
                if (contrato.UsuarioComercializadoraId.HasValue)
                {
                    usuario = await usuarioService.ObtenerPorIdAsync(contrato.UsuarioComercializadoraId.Value);
                }
                else if (!string.IsNullOrEmpty(contrato.Comercial))
                {
                    // Buscar usuario por nombre de usuario (username)
                    usuario = await context.Usuarios
                        .FirstOrDefaultAsync(u => u.NombreUsuario == contrato.Comercial);
                }
                
                // Obtener configuración de comisión específica para usuario + proveedor
                if (usuario != null)
                {
                    // Obtener el nombre del proveedor según el tipo de tarifa
                    string? nombreProveedor = tipoTarifa switch
                    {
                        "Energia" => contrato.EnComercializadora,
                        "Telefonia" => contrato.OperadoraTel,
                        "Alarma" => contrato.EmpresaAlarma,
                        _ => null
                    };

                    // Buscar el ID del proveedor por nombre
                    int? proveedorId = null;
                    if (!string.IsNullOrEmpty(nombreProveedor))
                    {
                        proveedorId = tipoTarifa switch
                        {
                            "Energia" => (await context.Comercializadoras
                                .FirstOrDefaultAsync(c => c.Nombre == nombreProveedor))?.Id,
                            "Telefonia" => (await context.Operadoras
                                .FirstOrDefaultAsync(o => o.Nombre == nombreProveedor))?.Id,
                            "Alarma" => (await context.EmpresasAlarmas
                                .FirstOrDefaultAsync(e => e.Nombre == nombreProveedor))?.Id,
                            _ => null
                        };
                    }

                    // Obtener la configuración de comisión para este usuario + proveedor
                    if (proveedorId.HasValue)
                    {
                        string tipoProveedor = tipoTarifa switch
                        {
                            "Energia" => "Comercializadora",
                            "Telefonia" => "Operadora",
                            "Alarma" => "EmpresaAlarma",
                            _ => ""
                        };

                        var configuracion = await comisionService.ObtenerConfiguracionAsync(
                            usuario.Id, 
                            tipoProveedor, 
                            proveedorId.Value);

                        if (configuracion != null && configuracion.PorcentajeColaborador > 0)
                        {
                            comisionFinal = nuevaComision * (configuracion.PorcentajeColaborador / 100);
                            Console.WriteLine($"[ContratoService] Contrato {contrato.Id}: Aplicando {configuracion.PorcentajeColaborador}% de {nombreProveedor} = {comisionFinal}€");
                        }
                        else
                        {
                            Console.WriteLine($"[ContratoService] Contrato {contrato.Id}: No se encontró configuración de comisión para {usuario.NombreUsuario} + {nombreProveedor}");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"[ContratoService] Contrato {contrato.Id}: No se pudo determinar el proveedor ID (nombre: {nombreProveedor})");
                    }
                }

                contrato.Comision = comisionFinal;
                contrato.FechaModificacion = DateTime.Now;
                contratosActualizados++;
            }

            if (contratosActualizados > 0)
            {
                await context.SaveChangesAsync();
                Console.WriteLine($"[ContratoService] Recalculadas comisiones de {contratosActualizados} contratos de tipo {tipoTarifa} con tarifa ID {tarifaId} (nombre: {nombreTarifa})");
            }

            return contratosActualizados;
        }
    }
}
