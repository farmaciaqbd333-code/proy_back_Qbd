-- =====================================================================
-- Módulo Clínica (web): agenda de médicos, asistentes, pacientes, historia clínica y recetas.
-- Idempotente: se ejecuta sola al arrancar la API (Data/DatabaseStartupMigrator.cs). Solo crea tablas nuevas.
-- El médico se identifica por su CMP normalizado (igual que medico_acceso).
-- =====================================================================

CREATE TABLE IF NOT EXISTS clinica_agenda (
    cmp VARCHAR(20) PRIMARY KEY,
    activa BOOLEAN NOT NULL DEFAULT FALSE,
    duracion_min INT NOT NULL DEFAULT 30,
    fecha_modificacion TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS clinica_horario (
    id SERIAL PRIMARY KEY,
    cmp VARCHAR(20) NOT NULL,
    dia_semana INT NOT NULL CHECK (dia_semana BETWEEN 0 AND 6),
    desde TIME NOT NULL,
    hasta TIME NOT NULL,
    sede_id INT NULL
);
CREATE INDEX IF NOT EXISTS idx_clinica_horario_cmp ON clinica_horario(cmp);

CREATE TABLE IF NOT EXISTS clinica_bloqueo (
    id SERIAL PRIMARY KEY,
    cmp VARCHAR(20) NOT NULL,
    fecha DATE NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_clinica_bloqueo ON clinica_bloqueo(cmp, fecha);

CREATE TABLE IF NOT EXISTS clinica_asistente (
    id SERIAL PRIMARY KEY,
    cmp VARCHAR(20) NOT NULL,
    documento VARCHAR(12) NOT NULL,
    nombre VARCHAR(200) NOT NULL,
    telefono VARCHAR(20) NULL,
    contrasena_hash TEXT NULL,
    activo BOOLEAN NOT NULL DEFAULT TRUE,
    debe_cambiar BOOLEAN NOT NULL DEFAULT TRUE,
    version_token INT NOT NULL DEFAULT 1,
    intentos_fallidos INT NOT NULL DEFAULT 0,
    bloqueado_hasta TIMESTAMP NULL,
    ultimo_ingreso TIMESTAMP NULL,
    fecha_creacion TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_clinica_asistente_doc ON clinica_asistente(documento);

CREATE TABLE IF NOT EXISTS clinica_paciente (
    id SERIAL PRIMARY KEY,
    documento VARCHAR(12) NOT NULL,
    nombre VARCHAR(200) NOT NULL,
    fecha_nacimiento DATE NULL,
    telefono VARCHAR(20) NULL,
    correo VARCHAR(120) NULL,
    alergias TEXT NULL,
    antecedentes TEXT NULL,
    verificado BOOLEAN NOT NULL DEFAULT FALSE,
    fecha_consentimiento TIMESTAMP NULL,
    contrasena_hash TEXT NULL,
    activo BOOLEAN NOT NULL DEFAULT TRUE,
    debe_cambiar BOOLEAN NOT NULL DEFAULT FALSE,
    version_token INT NOT NULL DEFAULT 1,
    intentos_fallidos INT NOT NULL DEFAULT 0,
    bloqueado_hasta TIMESTAMP NULL,
    ultimo_ingreso TIMESTAMP NULL,
    fecha_creacion TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_clinica_paciente_doc ON clinica_paciente(documento);

CREATE TABLE IF NOT EXISTS clinica_cita (
    id SERIAL PRIMARY KEY,
    paciente_id INT NOT NULL REFERENCES clinica_paciente(id),
    cmp VARCHAR(20) NOT NULL,
    sede_id INT NULL,
    fecha DATE NOT NULL,
    hora TIME NOT NULL,
    duracion_min INT NOT NULL,
    estado VARCHAR(20) NOT NULL DEFAULT 'RESERVADA',
    es_general BOOLEAN NOT NULL DEFAULT FALSE,
    origen VARCHAR(10) NOT NULL DEFAULT 'PACIENTE',
    motivo VARCHAR(500) NULL,
    tipo VARCHAR(30) NULL,
    valor NUMERIC(10,2) NULL,
    respuesta VARCHAR(500) NULL,
    cobro_qbd BOOLEAN NOT NULL DEFAULT FALSE,
    pagado NUMERIC(10,2) NOT NULL DEFAULT 0,
    ingreso TIMESTAMP NULL,
    usuario VARCHAR(200) NULL,
    fecha_creacion TIMESTAMP NOT NULL DEFAULT NOW(),
    fecha_modificacion TIMESTAMP NOT NULL DEFAULT NOW()
);
-- Tablas creadas antes de la agenda por horas
ALTER TABLE clinica_cita ADD COLUMN IF NOT EXISTS tipo VARCHAR(30) NULL;
ALTER TABLE clinica_cita ADD COLUMN IF NOT EXISTS valor NUMERIC(10,2) NULL;
-- Tablas creadas antes de los cobros
ALTER TABLE clinica_cita ADD COLUMN IF NOT EXISTS cobro_qbd BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE clinica_cita ADD COLUMN IF NOT EXISTS pagado NUMERIC(10,2) NOT NULL DEFAULT 0;
ALTER TABLE clinica_cita ADD COLUMN IF NOT EXISTS ingreso TIMESTAMP NULL;
ALTER TABLE clinica_cita ADD COLUMN IF NOT EXISTS usuario VARCHAR(200) NULL;
CREATE INDEX IF NOT EXISTS idx_clinica_cita_fecha ON clinica_cita(fecha, cmp);
CREATE INDEX IF NOT EXISTS idx_clinica_cita_paciente ON clinica_cita(paciente_id);
-- Dos pacientes no pueden tomar la misma hora del mismo médico
CREATE UNIQUE INDEX IF NOT EXISTS ux_clinica_cita_hora ON clinica_cita(cmp, fecha, hora) WHERE estado <> 'CANCELADA';

-- Adelantos y saldos de las citas que cobra QBD. Un pago no se borra: se anula
CREATE TABLE IF NOT EXISTS clinica_pago (
    id SERIAL PRIMARY KEY,
    cita_id INT NOT NULL REFERENCES clinica_cita(id),
    fecha TIMESTAMP NOT NULL,
    modalidad VARCHAR(30) NOT NULL,
    operacion VARCHAR(60) NULL,
    importe NUMERIC(10,2) NOT NULL CHECK (importe > 0),
    usuario_id INT NOT NULL,
    usuario VARCHAR(200) NULL,
    anulado BOOLEAN NOT NULL DEFAULT FALSE,
    motivo_anulacion VARCHAR(300) NULL,
    anulado_por VARCHAR(200) NULL,
    fecha_anulacion TIMESTAMP NULL
);
CREATE INDEX IF NOT EXISTS idx_clinica_pago_cita ON clinica_pago(cita_id);
CREATE INDEX IF NOT EXISTS idx_clinica_pago_fecha ON clinica_pago(fecha);

-- Datos del paciente que anota cada consultorio (otro médico no los ve)
CREATE TABLE IF NOT EXISTS clinica_ficha (
    id SERIAL PRIMARY KEY,
    paciente_id INT NOT NULL REFERENCES clinica_paciente(id),
    cmp VARCHAR(20) NOT NULL,
    telefono2 VARCHAR(20) NULL,
    sexo VARCHAR(12) NULL,
    estado_civil VARCHAR(20) NULL,
    profesion VARCHAR(120) NULL,
    seguro VARCHAR(120) NULL,
    credencial VARCHAR(60) NULL,
    responsable VARCHAR(200) NULL,
    responsable_documento VARCHAR(12) NULL,
    procedencia VARCHAR(120) NULL,
    peso NUMERIC(5,1) NULL,
    altura INT NULL,
    direccion VARCHAR(200) NULL,
    referencia VARCHAR(200) NULL,
    distrito VARCHAR(100) NULL,
    ciudad VARCHAR(100) NULL,
    zona VARCHAR(10) NULL,
    aviso VARCHAR(200) NULL,
    info VARCHAR(2000) NULL,
    foto TEXT NULL,
    fecha_modificacion TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_clinica_ficha ON clinica_ficha(paciente_id, cmp);

CREATE TABLE IF NOT EXISTS clinica_nota_dia (
    id SERIAL PRIMARY KEY,
    cmp VARCHAR(20) NOT NULL,
    fecha DATE NOT NULL,
    texto VARCHAR(2000) NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_clinica_nota_dia ON clinica_nota_dia(cmp, fecha);

-- Tipos de cita de cada médico. Sin filas = los iniciales (TiposCita)
CREATE TABLE IF NOT EXISTS clinica_tipo_cita (
    id SERIAL PRIMARY KEY,
    cmp VARCHAR(20) NOT NULL,
    nombre VARCHAR(30) NOT NULL,
    valor NUMERIC(10,2) NULL,
    periodos INT NOT NULL DEFAULT 1,
    color VARCHAR(7) NOT NULL,
    orden INT NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS idx_clinica_tipo_cita ON clinica_tipo_cita(cmp);

CREATE TABLE IF NOT EXISTS clinica_atencion (
    id SERIAL PRIMARY KEY,
    paciente_id INT NOT NULL REFERENCES clinica_paciente(id),
    cmp VARCHAR(20) NOT NULL,
    cita_id INT NULL,
    fecha TIMESTAMP NOT NULL,
    motivo TEXT NOT NULL,
    examen TEXT NULL,
    diagnostico TEXT NOT NULL,
    indicaciones TEXT NULL,
    notas_privadas TEXT NULL,
    fecha_modificacion TIMESTAMP NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_clinica_atencion_paciente ON clinica_atencion(paciente_id, cmp);

CREATE TABLE IF NOT EXISTS clinica_receta (
    id SERIAL PRIMARY KEY,
    paciente_id INT NOT NULL REFERENCES clinica_paciente(id),
    cmp VARCHAR(20) NOT NULL,
    atencion_id INT NULL,
    fecha TIMESTAMP NOT NULL,
    indicaciones TEXT NULL,
    anulada BOOLEAN NOT NULL DEFAULT FALSE,
    pedido_medico_id INT NULL
);
CREATE INDEX IF NOT EXISTS idx_clinica_receta_paciente ON clinica_receta(paciente_id, cmp);

CREATE TABLE IF NOT EXISTS clinica_receta_item (
    id SERIAL PRIMARY KEY,
    receta_id INT NOT NULL REFERENCES clinica_receta(id) ON DELETE CASCADE,
    lista_precio_id INT NULL,
    descripcion TEXT NOT NULL,
    cantidad INT NOT NULL CHECK (cantidad > 0),
    forma_farmaceutica VARCHAR(60) NULL,
    contenido NUMERIC(10,2) NULL,
    um VARCHAR(10) NULL,
    diagnostico VARCHAR(200) NULL,
    zona_aplicacion VARCHAR(200) NULL,
    indicaciones VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS idx_clinica_receta_item ON clinica_receta_item(receta_id);
