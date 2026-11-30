-- Ejecutar en la base de datos de cada empresa antes de usar CUPS de 22 caracteres.
-- Conserva nulabilidad, valor por defecto, juego de caracteres, colación y comentario.
DROP PROCEDURE IF EXISTS MigrarLongitudCups;

DELIMITER //
CREATE PROCEDURE MigrarLongitudCups()
BEGIN
    DECLARE terminado BOOLEAN DEFAULT FALSE;
    DECLARE nombre_columna VARCHAR(64);
    DECLARE longitud_columna BIGINT;
    DECLARE nullable_columna VARCHAR(3);
    DECLARE defecto_columna LONGTEXT;
    DECLARE charset_columna VARCHAR(64);
    DECLARE collation_columna VARCHAR(64);
    DECLARE comentario_columna TEXT;
    DECLARE columnas CURSOR FOR
        SELECT COLUMN_NAME, CHARACTER_MAXIMUM_LENGTH, IS_NULLABLE, COLUMN_DEFAULT,
               CHARACTER_SET_NAME, COLLATION_NAME, COLUMN_COMMENT
        FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'contratos'
          AND COLUMN_NAME IN ('en_CUPS', 'en_CUPSGas');
    DECLARE CONTINUE HANDLER FOR NOT FOUND SET terminado = TRUE;

    IF (SELECT COUNT(*) FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'contratos'
          AND COLUMN_NAME IN ('en_CUPS', 'en_CUPSGas')
          AND DATA_TYPE = 'varchar' AND EXTRA = '') <> 2 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Revise las columnas CUPS: faltan o tienen una definición no compatible con esta migración.';
    END IF;

    OPEN columnas;
    bucle: LOOP
        FETCH columnas INTO nombre_columna, longitud_columna, nullable_columna, defecto_columna,
                            charset_columna, collation_columna, comentario_columna;
        IF terminado THEN LEAVE bucle; END IF;
        IF longitud_columna < 22 THEN
            SET @sql_cups = CONCAT(
                'ALTER TABLE `contratos` MODIFY COLUMN `', REPLACE(nombre_columna, '`', '``'),
                '` VARCHAR(22) CHARACTER SET `', REPLACE(charset_columna, '`', '``'),
                '` COLLATE `', REPLACE(collation_columna, '`', '``'), '` ',
                IF(nullable_columna = 'YES', 'NULL', 'NOT NULL'),
                IF(defecto_columna IS NOT NULL, CONCAT(' DEFAULT ', QUOTE(defecto_columna)),
                   IF(nullable_columna = 'YES', ' DEFAULT NULL', '')),
                ' COMMENT ', QUOTE(comentario_columna));
            PREPARE sentencia_cups FROM @sql_cups;
            EXECUTE sentencia_cups;
            DEALLOCATE PREPARE sentencia_cups;
        END IF;
    END LOOP;
    CLOSE columnas;
END//
DELIMITER ;

CALL MigrarLongitudCups();
DROP PROCEDURE MigrarLongitudCups;
