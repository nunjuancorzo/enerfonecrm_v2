-- El superadministrador tiene un identificador virtual, por lo que usuario_id no lleva clave externa.
CREATE TABLE IF NOT EXISTS avisos_contratos_leidos (
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    id_empresa INT NOT NULL,
    usuario_id INT NOT NULL,
    contratos_vistos LONGTEXT NOT NULL,
    UNIQUE KEY idx_avisos_contratos_usuario (id_empresa, usuario_id)
) CHARACTER SET utf8mb4;
