-- Ejecutar en la base de datos seleccionada. No elimina datos ni reinicia IDs.
DROP PROCEDURE IF EXISTS AgregarColumnaRenovaciones;
DELIMITER //
CREATE PROCEDURE AgregarColumnaRenovaciones(IN tabla VARCHAR(64), IN columna VARCHAR(64), IN definicion VARCHAR(255))
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = tabla AND COLUMN_NAME = columna) THEN
        SET @ddl = CONCAT('ALTER TABLE `', tabla, '` ADD COLUMN `', columna, '` ', definicion);
        PREPARE renovacion_ddl FROM @ddl;
        EXECUTE renovacion_ddl;
        DEALLOCATE PREPARE renovacion_ddl;
    END IF;
END//
DELIMITER ;

CALL AgregarColumnaRenovaciones('contratos', 'es_renovacion', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL AgregarColumnaRenovaciones('contratos', 'contrato_origen_id', 'INT NULL');
CALL AgregarColumnaRenovaciones('contratos', 'numero_renovacion', 'INT NOT NULL DEFAULT 0');
CALL AgregarColumnaRenovaciones('contratos', 'renovado_por_id', 'INT NULL');
CALL AgregarColumnaRenovaciones('contratos', 'renovacion_comisionable', 'TINYINT(1) NULL');
CALL AgregarColumnaRenovaciones('contratos', 'renovacion_descartada', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL AgregarColumnaRenovaciones('contratos', 'renovacion_descartada_motivo', 'VARCHAR(255) NULL');
CALL AgregarColumnaRenovaciones('contratos', 'renovacion_descartada_por', 'INT NULL');
CALL AgregarColumnaRenovaciones('contratos', 'renovacion_descartada_fecha', 'DATETIME NULL');
CALL AgregarColumnaRenovaciones('ficherosclientes', 'fecha_validez', 'DATE NULL');
CALL AgregarColumnaRenovaciones('ficherosclientes', 'validez_permanente', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL AgregarColumnaRenovaciones('ficherosclientes', 'nif_documento', 'VARCHAR(20) NULL');
CALL AgregarColumnaRenovaciones('ficheroscontratos', 'fecha_validez', 'DATE NULL');
CALL AgregarColumnaRenovaciones('ficheroscontratos', 'validez_permanente', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL AgregarColumnaRenovaciones('ficheroscontratos', 'nif_documento', 'VARCHAR(20) NULL');
CALL AgregarColumnaRenovaciones('ficheroscontratos', 'fichero_cliente_id', 'INT NULL');
DROP PROCEDURE AgregarColumnaRenovaciones;

DROP PROCEDURE IF EXISTS AgregarIndiceRenovaciones;
DELIMITER //
CREATE PROCEDURE AgregarIndiceRenovaciones(IN nombre VARCHAR(64), IN columna VARCHAR(64))
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'contratos' AND INDEX_NAME = nombre) THEN
        SET @ddl = CONCAT('CREATE INDEX `', nombre, '` ON contratos (`', columna, '`)');
        PREPARE renovacion_ddl FROM @ddl;
        EXECUTE renovacion_ddl;
        DEALLOCATE PREPARE renovacion_ddl;
    END IF;
END//
DELIMITER ;
CALL AgregarIndiceRenovaciones('idx_renov_activacion', 'fecha_activo');
CALL AgregarIndiceRenovaciones('idx_renov_origen', 'contrato_origen_id');
CALL AgregarIndiceRenovaciones('idx_renov_renovado', 'renovado_por_id');
DROP PROCEDURE AgregarIndiceRenovaciones;

CREATE TABLE IF NOT EXISTS renovaciones_config (
    id_empresa INT NOT NULL PRIMARY KEY,
    margen_dias_defecto INT NOT NULL DEFAULT 61,
    estados_visibles VARCHAR(500) NOT NULL DEFAULT 'Activo,Act/Facturable,En liquidación,Liquidado',
    estados_renovables VARCHAR(500) NOT NULL DEFAULT 'Liquidado',
    estados_renovado_fallido VARCHAR(500) NOT NULL DEFAULT 'Cancelado',
    estado_inicial_renovacion VARCHAR(100) NOT NULL DEFAULT 'Pte Carga'
) CHARACTER SET utf8mb4;

INSERT IGNORE INTO renovaciones_config (id_empresa) SELECT id_empresa FROM empresas;

CREATE TABLE IF NOT EXISTS renovaciones_documentos_pendientes (
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    id_empresa INT NOT NULL,
    id_contrato INT NOT NULL,
    tipo VARCHAR(100) NOT NULL,
    INDEX idx_renov_doc_contrato (id_empresa, id_contrato)
) CHARACTER SET utf8mb4;

CREATE TABLE IF NOT EXISTS renovaciones_notificaciones (
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    id_empresa INT NOT NULL,
    usuario_id INT NOT NULL,
    pendientes INT NOT NULL,
    vencidos INT NOT NULL,
    nuevos INT NOT NULL,
    no_leida TINYINT(1) NOT NULL,
    contratos LONGTEXT NOT NULL,
    fecha DATETIME NOT NULL,
    UNIQUE KEY idx_renov_notificacion_usuario (id_empresa, usuario_id)
) CHARACTER SET utf8mb4;
