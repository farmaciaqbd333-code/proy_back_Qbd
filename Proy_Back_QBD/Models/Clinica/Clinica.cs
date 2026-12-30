using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Proy_back_QBD.Models.Clinica
{
    // Módulo Clínica. Tablas en SQL/clinica.sql. "Cmp" es siempre el CMP normalizado (AppMedicoReglas.NormalizarCmp).

    /// <summary>Cuenta con contraseña del módulo: asistente o paciente.</summary>
    public abstract class CuentaClinica
    {
        [Key, Column("id")] public int Id { get; set; }
        /// <summary>DNI o carné; es el usuario con que ingresa. Único por tipo de cuenta.</summary>
        [Column("documento")] public string Documento { get; set; } = "";
        [Column("nombre")] public string Nombre { get; set; } = "";
        [Column("telefono")] public string? Telefono { get; set; }
        /// <summary>BCrypt. null = todavía no tiene contraseña (paciente registrado por el consultorio).</summary>
        [Column("contrasena_hash")] public string? ContrasenaHash { get; set; }
        [Column("activo")] public bool Activo { get; set; } = true;
        [Column("debe_cambiar")] public bool DebeCambiar { get; set; }
        /// <summary>Sube al cambiar la contraseña o desactivar: cierra las sesiones abiertas.</summary>
        [Column("version_token")] public int VersionToken { get; set; } = 1;
        [Column("intentos_fallidos")] public int IntentosFallidos { get; set; }
        [Column("bloqueado_hasta")] public DateTime? BloqueadoHasta { get; set; }
        [Column("ultimo_ingreso")] public DateTime? UltimoIngreso { get; set; }
        [Column("fecha_creacion")] public DateTime FechaCreacion { get; set; }
    }

    /// <summary>Asistente de UN médico (o clínica): maneja su agenda, no ve historias clínicas.</summary>
    [Table("clinica_asistente")]
    public class ClinicaAsistente : CuentaClinica
    {
        [Column("cmp")] public string Cmp { get; set; } = "";
    }

    [Table("clinica_paciente")]
    public class ClinicaPaciente : CuentaClinica
    {
        [Column("fecha_nacimiento")] public DateOnly? FechaNacimiento { get; set; }
        [Column("correo")] public string? Correo { get; set; }
        [Column("alergias")] public string? Alergias { get; set; }
        [Column("antecedentes")] public string? Antecedentes { get; set; }
        /// <summary>El consultorio o QBD vio su documento. Sin esto la cuenta NO ve la historia clínica:
        /// cualquiera podría registrarse con el DNI de otra persona.</summary>
        [Column("verificado")] public bool Verificado { get; set; }
        [Column("fecha_consentimiento")] public DateTime? FechaConsentimiento { get; set; }
    }

    [Table("clinica_agenda")]
    public class ClinicaAgenda
    {
        [Key, Column("cmp")] public string Cmp { get; set; } = "";
        /// <summary>true: aparece en la web y recibe reservas de pacientes.</summary>
        [Column("activa")] public bool Activa { get; set; }
        [Column("duracion_min")] public int DuracionMin { get; set; } = 30;
        [Column("fecha_modificacion")] public DateTime FechaModificacion { get; set; }
    }

    /// <summary>Tramo de atención semanal. SedeId null = su consultorio.</summary>
    [Table("clinica_horario")]
    public class ClinicaHorario
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        /// <summary>0 = domingo … 6 = sábado.</summary>
        [Column("dia_semana")] public int DiaSemana { get; set; }
        [Column("desde")] public TimeOnly Desde { get; set; }
        [Column("hasta")] public TimeOnly Hasta { get; set; }
        [Column("sede_id")] public int? SedeId { get; set; }
    }

    /// <summary>Día en que el médico no atiende (vacaciones, feriado).</summary>
    [Table("clinica_bloqueo")]
    public class ClinicaBloqueo
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("fecha")] public DateOnly Fecha { get; set; }
    }

    /// <summary>Datos del paciente que anota cada consultorio. Una por paciente y médico: otro médico no la ve, tampoco QBD.</summary>
    [Table("clinica_ficha")]
    public class ClinicaFicha
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("paciente_id")] public int PacienteId { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("telefono2")] public string? Telefono2 { get; set; }
        [Column("sexo")] public string? Sexo { get; set; }
        [Column("estado_civil")] public string? EstadoCivil { get; set; }
        [Column("profesion")] public string? Profesion { get; set; }
        [Column("seguro")] public string? Seguro { get; set; }
        [Column("credencial")] public string? Credencial { get; set; }
        [Column("responsable")] public string? Responsable { get; set; }
        [Column("responsable_documento")] public string? ResponsableDocumento { get; set; }
        [Column("procedencia")] public string? Procedencia { get; set; }
        /// <summary>Kilos.</summary>
        [Column("peso", TypeName = "numeric(5,1)")] public decimal? Peso { get; set; }
        /// <summary>Centímetros.</summary>
        [Column("altura")] public int? Altura { get; set; }
        [Column("direccion")] public string? Direccion { get; set; }
        [Column("referencia")] public string? Referencia { get; set; }
        [Column("distrito")] public string? Distrito { get; set; }
        [Column("ciudad")] public string? Ciudad { get; set; }
        [Column("zona")] public string? Zona { get; set; }
        /// <summary>Se muestra al abrir cada cita del paciente.</summary>
        [Column("aviso")] public string? Aviso { get; set; }
        [Column("info")] public string? Info { get; set; }
        /// <summary>data:image/jpeg;base64,… La web la reduce antes de enviarla.</summary>
        [Column("foto")] public string? Foto { get; set; }
        [Column("fecha_modificacion")] public DateTime FechaModificacion { get; set; }
        [ForeignKey(nameof(PacienteId))] public ClinicaPaciente? Paciente { get; set; }
    }

    /// <summary>Anotación del consultorio para un día de su agenda.</summary>
    [Table("clinica_nota_dia")]
    public class ClinicaNotaDia
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("fecha")] public DateOnly Fecha { get; set; }
        [Column("texto")] public string Texto { get; set; } = "";
    }

    [Table("clinica_cita")]
    public class ClinicaCita
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("paciente_id")] public int PacienteId { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("sede_id")] public int? SedeId { get; set; }
        [Column("fecha")] public DateOnly Fecha { get; set; }
        [Column("hora")] public TimeOnly Hora { get; set; }
        [Column("duracion_min")] public int DuracionMin { get; set; }
        [Column("estado")] public string Estado { get; set; } = EstadosCita.Reservada;
        /// <summary>El paciente pidió consulta general y el sistema eligió al médico libre.</summary>
        [Column("es_general")] public bool EsGeneral { get; set; }
        /// <summary>PACIENTE (web con cuenta), SIN CUENTA (web sin cuenta), MEDICO (médico o asistente) o QBD.</summary>
        [Column("origen")] public string Origen { get; set; } = OrigenesCita.Paciente;
        [Column("motivo")] public string? Motivo { get; set; }
        /// <summary>Nombre de uno de los tipos del médico (<see cref="ClinicaTipoCita"/>); null si no se indicó.</summary>
        [Column("tipo")] public string? Tipo { get; set; }
        /// <summary>Precio de la consulta en soles. Solo lo ven el consultorio y QBD.</summary>
        [Column("valor", TypeName = "numeric(10,2)")] public decimal? Valor { get; set; }
        /// <summary>Mensaje del consultorio para el paciente.</summary>
        [Column("respuesta")] public string? Respuesta { get; set; }
        /// <summary>QBD cobra la consulta: el paciente entra solo cuando completa el pago y se marca su ingreso.</summary>
        [Column("cobro_qbd")] public bool CobroQbd { get; set; }
        /// <summary>Suma de los pagos sin anular. Se comprueba al guardar para que dos cobros a la vez no se pisen.</summary>
        [Column("pagado", TypeName = "numeric(10,2)"), ConcurrencyCheck] public decimal Pagado { get; set; }
        /// <summary>Cuándo entró a la consulta.</summary>
        [Column("ingreso")] public DateTime? Ingreso { get; set; }
        /// <summary>Quién la registró en el sistema de QBD.</summary>
        [Column("usuario")] public string? Usuario { get; set; }
        [Column("fecha_creacion")] public DateTime FechaCreacion { get; set; }
        [Column("fecha_modificacion")] public DateTime FechaModificacion { get; set; }
        [ForeignKey(nameof(PacienteId))] public ClinicaPaciente? Paciente { get; set; }
    }

    /// <summary>Adelanto o saldo de una cita que cobra QBD. No se borra: se anula con un motivo.</summary>
    [Table("clinica_pago")]
    public class ClinicaPago
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("cita_id")] public int CitaId { get; set; }
        [Column("fecha")] public DateTime Fecha { get; set; }
        [Column("modalidad")] public string Modalidad { get; set; } = "";
        [Column("operacion")] public string? Operacion { get; set; }
        [Column("importe", TypeName = "numeric(10,2)")] public decimal Importe { get; set; }
        [Column("usuario_id")] public int UsuarioId { get; set; }
        [Column("usuario")] public string? Usuario { get; set; }
        [Column("anulado")] public bool Anulado { get; set; }
        [Column("motivo_anulacion")] public string? MotivoAnulacion { get; set; }
        [Column("anulado_por")] public string? AnuladoPor { get; set; }
        [Column("fecha_anulacion")] public DateTime? FechaAnulacion { get; set; }
        [ForeignKey(nameof(CitaId))] public ClinicaCita? Cita { get; set; }
    }

    /// <summary>Las mismas de Reporte de Caja.</summary>
    public static class ModalidadesPago
    {
        public const string Efectivo = "Efectivo";
        public static readonly string[] Todas = { Efectivo, "Yape", "Plin", "Transferencia", "Tarjeta de Crédito", "Tarjeta de Débito", "Depósito" };
    }

    /// <summary>Tipo de cita que define cada médico: al elegirlo se llenan el valor y la duración.</summary>
    [Table("clinica_tipo_cita")]
    public class ClinicaTipoCita
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("nombre")] public string Nombre { get; set; } = "";
        [Column("valor", TypeName = "numeric(10,2)")] public decimal? Valor { get; set; }
        /// <summary>Cuántas veces la duración normal de la cita.</summary>
        [Column("periodos")] public int Periodos { get; set; } = 1;
        /// <summary>#rrggbb</summary>
        [Column("color")] public string Color { get; set; } = "";
        [Column("orden")] public int Orden { get; set; }
    }

    /// <summary>Los que tiene un médico mientras no guarde los suyos.</summary>
    public static class TiposCita
    {
        public static readonly (string Nombre, string Color)[] Iniciales =
        {
            ("Consulta", "#0076be"), ("Primera consulta", "#7c3aed"), ("Control", "#0f9d8a"),
            ("Procedimiento", "#d97706"), ("Sesión", "#c026d3"), ("Urgencia", "#e5484d"),
        };
    }

    /// <summary>Tipos con que QBD registra las citas, además de los del médico.</summary>
    public static class TiposCitaQbd
    {
        public static readonly string[] Todos = { "Cita", "Control", "Pos Operatorio", "Primera Consulta", "Procedimiento", "Regreso", "Sesión", "Urgencia" };
    }

    public static class EstadosCita
    {
        public const string Reservada = "RESERVADA";
        public const string Confirmada = "CONFIRMADA";
        public const string Atendida = "ATENDIDA";
        public const string NoAsistio = "NO ASISTIO";
        public const string Cancelada = "CANCELADA";
        public static readonly string[] Todos = { Reservada, Confirmada, Atendida, NoAsistio, Cancelada };
        public static bool Abierta(string estado) => estado is Reservada or Confirmada;
    }

    public static class OrigenesCita
    {
        public const string Paciente = "PACIENTE";
        public const string Medico = "MEDICO";
        public const string Qbd = "QBD";
        /// <summary>Reservada en la web sin iniciar sesión: nadie comprobó quién la pidió.</summary>
        public const string SinCuenta = "SIN CUENTA";
    }

    /// <summary>Entrada de la historia clínica. Solo la ve el médico que la escribió y el paciente (sin las notas privadas).</summary>
    [Table("clinica_atencion")]
    public class ClinicaAtencion
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("paciente_id")] public int PacienteId { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("cita_id")] public int? CitaId { get; set; }
        [Column("fecha")] public DateTime Fecha { get; set; }
        [Column("motivo")] public string Motivo { get; set; } = "";
        [Column("examen")] public string? Examen { get; set; }
        [Column("diagnostico")] public string Diagnostico { get; set; } = "";
        [Column("indicaciones")] public string? Indicaciones { get; set; }
        [Column("notas_privadas")] public string? NotasPrivadas { get; set; }
        [Column("fecha_modificacion")] public DateTime FechaModificacion { get; set; }
    }

    [Table("clinica_receta")]
    public class ClinicaReceta
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("paciente_id")] public int PacienteId { get; set; }
        [Column("cmp")] public string Cmp { get; set; } = "";
        [Column("atencion_id")] public int? AtencionId { get; set; }
        [Column("fecha")] public DateTime Fecha { get; set; }
        [Column("indicaciones")] public string? Indicaciones { get; set; }
        [Column("anulada")] public bool Anulada { get; set; }
        /// <summary>Pedido (pedidos_medico) con que se envió a QBD para prepararla.</summary>
        [Column("pedido_medico_id")] public int? PedidoMedicoId { get; set; }
        [ForeignKey(nameof(ClinicaRecetaItem.RecetaId))] public List<ClinicaRecetaItem> Items { get; set; } = new();
    }

    /// <summary>Fórmula escrita a mano (ListaPrecioId null) o producto de la lista que QBD asignó al médico.</summary>
    [Table("clinica_receta_item")]
    public class ClinicaRecetaItem
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("receta_id")] public int RecetaId { get; set; }
        [Column("lista_precio_id")] public int? ListaPrecioId { get; set; }
        [Column("descripcion")] public string Descripcion { get; set; } = "";
        [Column("cantidad")] public int Cantidad { get; set; }
        [Column("forma_farmaceutica")] public string? FormaFarmaceutica { get; set; }
        [Column("contenido")] public decimal? Contenido { get; set; }
        [Column("um")] public string? Um { get; set; }
        [Column("diagnostico")] public string? Diagnostico { get; set; }
        [Column("zona_aplicacion")] public string? ZonaAplicacion { get; set; }
        [Column("indicaciones")] public string? Indicaciones { get; set; }
    }
}
