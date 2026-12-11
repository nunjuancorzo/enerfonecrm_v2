# Contrato de colaboración de Optime

La plantilla `EnerfoneCRM/Resources/optime_contrato_colaboracion.pdf` corresponde
al contrato de ESPECIALISTA OPTIME 2016, S.L. de octubre de 2026, de 25 páginas.
Se copia automáticamente al compilar y publicar.

## Datos del colaborador

El alta pública y la edición administrativa utilizan únicamente los datos
originales de la ficha: razón social, CIF/NIF, firmante, domicilio y email.
No se solicita el tipo de colaborador, el cargo ni la acreditación de representación.
Las casillas de autónomo/sociedad y los espacios de cargo y acreditación de la
plantilla quedan sin rellenar en los nuevos documentos, incluidos los firmados.

El formulario público exige una firma dibujada antes de enviar la ficha. Un
lienzo vacío, borrado o un clic sin trazo no cuentan como firma. El error aparece
junto al lienzo y el foco se dirige a él. El servidor comprueba que la firma sea
una imagen PNG con contenido visible antes de guardar la solicitud.
La creación administrativa mantiene el envío posterior de documentos a firma.

El PDF incorpora los datos de identificación, domicilio y email en la primera
página. La firma se sitúa en los recuadros del colaborador de las páginas 12, 18
y 25, con evidencia de firma en todas las páginas sin cubrir su numeración.
La autorización de actividad telefónica del Anexo III no se marca automáticamente.

## Compatibilidad

Esta versión no necesita columnas adicionales ni una migración para el contrato.
Si ya se aplicó la ampliación anterior, sus tres columnas no se utilizan; pueden
permanecer en la base de datos sin afectar al alta, la edición o la firma.

Las fichas existentes se pueden editar y utilizar para generar nuevos contratos
sin completar campos adicionales. No se modifican los documentos ya firmados.

Los enlaces de firma pendientes se completan sobre el PDF original almacenado,
sin sustituir sus condiciones ni sus datos por la nueva plantilla. Se mantiene
la compatibilidad con el contrato anterior de 19 páginas. Para enviar la nueva
versión a una ficha existente, reenviar el contrato desde
la administración de Optime.

La adenda de adhesión y el código de buenas prácticas conservan sus plantillas.
