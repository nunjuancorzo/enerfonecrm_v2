# Renovaciones de energía

El módulo `/renovaciones` gestiona contratos de luz y gas según la especificación
Renovaciones CRM Enerfone (01/12/2026).

## Instalación

Antes de arrancar esta versión, ejecutar `EnerfoneCRM/Data/MigrarRenovaciones.sql`
en la base de datos correspondiente. El script es repetible, conserva los contratos
y sus IDs y no actualiza la documentación antigua con fechas inventadas.
No aplicar automáticamente este script en producción.

La configuración es independiente por empresa. Administración puede cambiar
el margen por defecto desde Renovaciones; inicialmente son 61 días.
Los estados visibles, renovables, fallidos y el estado inicial están en
`renovaciones_config`, usando los nombres reales del CRM.

## Funcionamiento

- El aniversario es `fecha_activo + 1 año natural`; el 29 de febrero pasa al
  28 de febrero del año siguiente. Los días se calculan al consultar.
- Se muestran Activo, Act/Facturable, En liquidación y Liquidado. Los vencidos
  no tienen límite de antigüedad. Sin activación, descartados y contratos con
  una renovación vigente no aparecen.
- Solo Liquidado permite renovar con la configuración inicial. El margen del
  filtro no cambia la configuración. El listado se exporta a Excel.
- Acciones y Días son las primeras columnas. La paginación es como en contratos,
  con 10, 25 o 50 filas por página. Al aplicar filtros se vuelve a la primera página;
  Excel sigue incluyendo todos los resultados filtrados, no solo la página visible.
- Colaborador ve y renueva exclusivamente sus contratos. BackOffice con acceso
  a contratos y Administración ven todos los de la empresa. Solo estos últimos
  pueden descartar con motivo y reabrir desde la ficha.
- La renovación bloquea el original en una transacción, crea un contrato normal
  en Pte Carga y vincula ambos contratos. El código visible es R seguido del ID;
  no cambia la numeración. Las sucesivas vueltas tienen una sola R.
- No se copian fechas de activación/baja, contrato externo, documentación
  contractual, factura, liquidación, comisión ni observaciones internas.
- Solo hay comisión si cambia la comercializadora respecto al origen. Se
  recalcula la marca al editar y se mantiene a cero en la misma compañía.
- Al cancelar una renovación, su original vuelve al listado. No se permite
  reactivar una renovación anterior si el original ya tiene otra vigente.

## Documentación

En las cargas de DNI de clientes y contratos se exige fecha de validez o
Permanente. Se guarda el NIF de la persona del documento; para una Pyme es el
del representante, no el CIF.

Un DNI permanente o válido hasta hoy inclusive se reutiliza mediante una
referencia al fichero del cliente, sin duplicar su contenido. Un DNI antiguo sin
fecha o caducado debe aportarse de nuevo. No puede eliminarse un fichero
referenciado por una renovación.

La ficha muestra los vínculos de renovación y la documentación pendiente.
La factura reciente se aporta en Facturas del contrato; el DNI, contrato firmado
y consentimiento de venta presencial se aportan en Documentación de la
renovación. La firma electrónica o manual del flujo habitual también cubre el
contrato firmado. Los cambios de titular deben guardarse antes de subir sus
documentos. No se puede pasar a Activo con documentación pendiente.

## Avisos

La entrada de menú muestra el número de pendientes de la empresa o del
colaborador. La campanita tiene un único aviso de renovaciones por usuario,
con pendientes, vencidos y nuevos. Se marca otra vez como no leído cuando
entran nuevos IDs, incluso si el total no aumenta.

Los avisos se actualizan al renovar, descartar y reabrir; el menú también los
refresca periódicamente. Una tarea del servidor los recalcula al arrancar y
diariamente a las 08:00, usando la fecha/hora local del servidor.

Los avisos anteriores de modificaciones se guardaban en sesión, sin una tabla
general de notificaciones. Se añade `renovaciones_notificaciones` para conservar
el estado diario y la lectura, integrándola en la misma campanita.
