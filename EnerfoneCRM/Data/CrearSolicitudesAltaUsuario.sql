-- Ejecutar antes de publicar la funcionalidad de invitaciones.
CREATE TABLE IF NOT EXISTS solicitudes_alta_usuario (
    id INT NOT NULL AUTO_INCREMENT,
    id_empresa INT NOT NULL,
    token_hash CHAR(64) NOT NULL,
    email VARCHAR(45) NOT NULL,
    rol VARCHAR(45) NOT NULL,
    fecha_creacion_utc DATETIME(6) NOT NULL,
    fecha_caducidad_utc DATETIME(6) NOT NULL,
    fecha_completada_utc DATETIME(6) NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_solicitudes_alta_token (token_hash),
    UNIQUE KEY ux_solicitudes_alta_empresa_email (id_empresa, email),
    KEY ix_solicitudes_alta_empresa (id_empresa)
) CHARACTER SET utf8mb4;
