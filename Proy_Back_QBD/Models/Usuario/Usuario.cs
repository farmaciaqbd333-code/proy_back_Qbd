using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using proy_back_Qbd.Models;
using proy_back_Qbd.Models.ProductoIntermedio;

namespace Proy_back_QBD.Models
{

    [Table("usuarios")]
    public class Usuario
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public int Id { get; set; }  // Puede ser nulo 
        [Column("contrasena")]
        public required string Contrasena { get; set; }  // Puede ser nulo        
        [JsonIgnore]
        public TipoUsuario? Tipo { get; set; }  // Puede ser nulo
        [Column("tipo_id")]
        public int? TipoId { get; set; }  // Puede ser nulo
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        [Column("fecha_creacion")]
        public DateTime? FechaCreacion { get; set; }  // Puede ser nulo        
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        [Column("fecha_modificacion")]
        public DateTime? FechaModificacion { get; set; }  // Puede ser nulo
        [Column("creador_id")]
        public int? CreadorId { get; set; }
        [JsonIgnore]
        public Usuario? Creador { get; set; }
        [Column("modificador_id")]
        public int? ModificadorId { get; set; }
        [JsonIgnore]
        public Usuario? Modificador { get; set; }
        [Column("horario_entrada")]
        public TimeOnly? HorarioEntrada { get; set; }  // Puede ser nulo
        [Column("horario_salida")]
        public TimeOnly? HorarioSalida { get; set; }  // Puede ser nulo
        /// <summary>Horario rotativo: uno por día de la semana. Vacío = horario fijo (las columnas horario_*).</summary>
        [JsonIgnore]
        public List<UsuarioHorarioDia> HorariosDia { get; set; } = new();
        [Column("estado")]
        public bool Estado { get; set; } = true;
        [JsonIgnore]
        public Persona? Persona { get; set; }  // Puede ser nulo
        [Column("persona_id")]
        public int? PersonaId { get; set; }  // Puede ser nulo
        [Column("cqfp")]
        public string? CQFP { get; set; }  // Puede ser nulo
        [Column("sedeId")]
        public int? SedeId { get; set; }  // Puede ser nulo
        [JsonIgnore]
        public Sede? Sede { get; set; }  // Puede ser nulo
        [Column("horario_almuerzo")]
        public TimeOnly? HorarioAlmuerzo { get; set; }  // Puede ser nulo
        [Column("horario_regreso")]
        public TimeOnly? HorarioRegreso { get; set; }  // Puede ser nulo
        [Column("codigo")]
        public string? Codigo { get; set; }
        [Column("id_general")]
        public int? IdGeneral { get; set; }
        /// <summary>Casilla "Dar acceso a Clínica": entra a ese módulo además de los de su rol.</summary>
        [Column("acceso_clinica")]
        public bool AccesoClinica { get; set; }
        [JsonIgnore]
        public List<Asistencia>? AsistenciasCreadas { get; set; }
        [JsonIgnore]
        public List<Asistencia>? AsistenciasModificadas { get; set; }
        [JsonIgnore]
        public List<Especialidad>? EspecialidadsCreadas { get; set; }
        [JsonIgnore]
        public List<Especialidad>? EspecialidadsModificadas { get; set; }
        [JsonIgnore]
        public List<Formula>? FormulasCreadas { get; set; }
        [JsonIgnore]
        public List<Formula>? FormulasModificadas { get; set; }
        [JsonIgnore]
        public List<Medico>? MedicosCreadas { get; set; }
        [JsonIgnore]
        public List<Medico>? MedicosModificadas { get; set; }
        [JsonIgnore]
        public List<Paciente>? PacientesCreadas { get; set; }
        [JsonIgnore]
        public List<Paciente>? PacientesModificadas { get; set; }
        [JsonIgnore]
        public List<Pedido>? PedidosCreadas { get; set; }
        [JsonIgnore]
        public List<Pedido>? PedidosModificadas { get; set; }
        [JsonIgnore]
        public List<Persona>? PersonasCreadas { get; set; }
        [JsonIgnore]
        public List<Persona>? PersonasModificadas { get; set; }
        [JsonIgnore]
        public List<Sede>? SedesCreadas { get; set; }
        [JsonIgnore]
        public List<Sede>? SedesModificadas { get; set; }
        [JsonIgnore]
        public List<Usuario>? UsuariosCreadas { get; set; }
        [JsonIgnore]
        public List<Usuario>? UsuariosModificadas { get; set; }
        [JsonIgnore]
        public List<TipoUsuario>? TUCreadas { get; set; }
        [JsonIgnore]
        public List<TipoUsuario>? TUModificadas { get; set; }
        [JsonIgnore]
        public List<ProdTerm>? PTCreados { get; set; }
        [JsonIgnore]
        public List<ProdTerm>? PTModificados { get; set; }
        [JsonIgnore]
        public List<Cobro>? CobrosCreadas { get; set; }
        [JsonIgnore]
        public List<Cobro>? CobrosModificadas { get; set; }
        [JsonIgnore]
        public List<Laboratorio>? LaboratorioCreadas { get; set; }
        [JsonIgnore]
        public List<Laboratorio>? LaboratorioModificadas { get; set; }
        [JsonIgnore]
        public List<Laboratorio>? FormulasAutorizadas { get; set; }
        [JsonIgnore]
        public List<Laboratorio>? FormulasElaboradas { get; set; }
        [JsonIgnore]
        public List<Producto>? ProductoCreadas { get; set; }
        [JsonIgnore]
        public List<Producto>? ProductoModificadas { get; set; }
        [JsonIgnore]
        public List<Empaque>? EmpaquesCreadas { get; set; }
        [JsonIgnore]
        public List<Empaque>? EmpaquesModificadas { get; set; }
        [JsonIgnore]
        public List<FormulaCC>? FormulaCCsCreadas { get; set; }
        [JsonIgnore]
        public List<FormulaCC>? FormulaCCsModificadas { get; set; }
        [JsonIgnore]
        public List<Insumo>? InsumosCreadas { get; set; }
        [JsonIgnore]
        public List<Insumo>? InsumosModificadas { get; set; }
        [JsonIgnore]
        public List<InsumoR>? InsumoRsCreadas { get; set; }
        [JsonIgnore]
        public List<InsumoR>? InsumoRsModificadas { get; set; }
        [JsonIgnore]
        public List<FormulaRapida>? FormulaRsCreadas { get; set; }
        [JsonIgnore]
        public List<FormulaRapida>? FormulasRsModificadas { get; set; }
        [JsonIgnore]
        public List<Compra>? ComprasCreadas { get; set; }
        [JsonIgnore]
        public List<Compra>? ComprasModificadas { get; set; }
        [JsonIgnore]
        public List<CompraInsumos>? DetalleComprasInsumoCreadas { get; set; }
        [JsonIgnore]
        public List<CompraInsumos>? DetalleCompraInsumosModificadas { get; set; }
        [JsonIgnore]
        public List<CompraOtros>? DetalleComprasCreadas { get; set; }
        [JsonIgnore]
        public List<CompraOtros>? DetalleComprasModificadas { get; set; }
        [JsonIgnore]
        public List<CompraEmpaque>? DetalleComprasEmpaquesCreadas { get; set; }
        [JsonIgnore]
        public List<CompraEmpaque>? DetalleComprasEmpaquesModificadas { get; set; }
        [JsonIgnore]
        public List<CompraProducto>? DetalleCompraProductoCreadas { get; set; }
        [JsonIgnore]
        public List<CompraProducto>? DetalleCompraProductoModificadas { get; set; }
        [JsonIgnore]
        public List<CompraEconomato>? DetalleCompraEconomatoCreadas { get; set; }
        [JsonIgnore]
        public List<CompraEconomato>? DetalleCompraEconomatoModificadas { get; set; }
        [JsonIgnore]
        public List<Proveedor>? ProveedoresCreados { get; set; }
        [JsonIgnore]
        public List<Proveedor>? ProveedoresModificados { get; set; }
        [JsonIgnore]
        public List<NotaSalida>? NotaSalidaCreadas { get; set; }
        [JsonIgnore]
        public List<NotaSalida>? NotaSalidaModificadas { get; set; }
        [JsonIgnore]
        public List<NotaSalidaInsumo>? NotaSalidaInsumoCreadas { get; set; }
        [JsonIgnore]
        public List<NotaSalidaInsumo>? NotaSalidaInsumoModificadas { get; set; }
        [JsonIgnore]
        public List<Paquete>? PaquetesCreados { get; set; }
        [JsonIgnore]
        public List<Paquete>? PaquetesModificados { get; set; }
        [JsonIgnore]
        public List<PaqueteSa>? PaquetesSACreados { get; set; }
        [JsonIgnore]
        public List<PaqueteSa>? PaquetesSAModificados { get; set; }
        [JsonIgnore] public List<ProductoIntermedio>? ProductosIntermediosCreados { get; set; }
        [JsonIgnore] public List<ProductoIntermedio>? ProductosIntermediosModificados { get; set; }
        [JsonIgnore] public List<InsumoProductoIntermedio>? InsumoProductoIntermedioCreados { get; set; }
        [JsonIgnore] public List<InsumoProductoIntermedio>? InsumoProductoIntermedioModificados { get; set; }
        [JsonIgnore] public List<ProductoIntermedio>? ProductosIntermediosElaborados { get; set; }
        [JsonIgnore] public List<ProductoIntermedio>? ProductosIntermediosAutorizados { get; set; }
        [JsonIgnore] public List<StockInsumoProductoIntermedio> StockInsumoProductoIntermedioCreados { get; set; } = new();
        [JsonIgnore] public List<StockInsumoProductoIntermedio> StockInsumoProductoIntermedioModificados { get; set; } = new();
        [JsonIgnore] public List<NotaSalidaEmpaque> NotaSalidaEmpaqueModificados { get; set; } = new();
        [JsonIgnore] public List<NotaSalidaEconomato> NotaSalidaEconomatoModificados { get; set; } = new();
        [JsonIgnore] public List<NotaSalidaProducto> NotaSalidaProductoModificados { get; set; } = new();
        [JsonIgnore] public List<NotaSalidaEmpaque> NotaSalidaEmpaqueCreados { get; set; } = new();
        [JsonIgnore] public List<NotaSalidaEconomato> NotaSalidaEconomatoCreados { get; set; } = new();
        [JsonIgnore] public List<NotaSalidaProducto> NotaSalidaProductoCreados { get; set; } = new();
        [JsonIgnore] public List<AjusteInsumo> AjusteInsumos { get; set; } = new();
        [JsonIgnore] public List<AjusteEconomato> AjusteEconomatos { get; set; } = new();
        [JsonIgnore] public List<AjusteEmpaque> AjusteEmpaques { get; set; } = new();
        [JsonIgnore] public List<AjusteProducto> AjusteProductos { get; set; } = new();
    }
    [Table("tipos_usuario")]
    public class TipoUsuario
    {

        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public int? Id { get; set; }  // Puede ser nulo 
        [Column("nombre")]
        public string? Nombre { get; set; }  // Puede ser nulo
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        [Column("fecha_creacion")]
        public DateTime FechaCreacion { get; set; }  // Puede ser nulo        
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        [Column("fecha_modificacion")]
        public DateTime FechaModificacion { get; set; }  // Puede ser nulo
        [Column("creador_id")]
        public int? CreadorId { get; set; }
        [JsonIgnore]
        public Usuario? Creador { get; set; }
        [Column("modificador_id")]
        public int? ModificadorId { get; set; }
        [JsonIgnore]
        public Usuario? Modificador { get; set; }
        [JsonIgnore]
        public List<Usuario>? Usuarios { get; set; }
    }
}