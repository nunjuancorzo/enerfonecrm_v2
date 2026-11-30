-- Ejecutar en la base de datos de cada empresa antes de desplegar esta version.
DROP PROCEDURE IF EXISTS MigrarFechaBajaContrato;

DELIMITER //
CREATE PROCEDURE MigrarFechaBajaContrato()
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE()
          AND TABLE_NAME = 'contratos'
          AND COLUMN_NAME = 'fecha_baja'
    ) THEN
        ALTER TABLE contratos ADD COLUMN fecha_baja DATETIME NULL;
    END IF;
END//
DELIMITER ;

CALL MigrarFechaBajaContrato();
DROP PROCEDURE MigrarFechaBajaContrato;
