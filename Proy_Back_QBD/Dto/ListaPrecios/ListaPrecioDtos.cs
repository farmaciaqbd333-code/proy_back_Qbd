namespace Proy_back_QBD.Dto.ListaPrecios
{
    /// <summary>Datos de un producto de la lista de precios.</summary>
    public class ListaPrecioReq
    {
        public string? CodigoS { get; set; }
        public string? CodigoA { get; set; }
        public string? CodigoB { get; set; }
        public string? CodigoC { get; set; }
        public string? Producto { get; set; }
        public string? Ifas { get; set; }
        public decimal? PrecioS { get; set; }
        public decimal? PrecioA { get; set; }
        public decimal? PrecioB { get; set; }
        public decimal? PrecioC { get; set; }
        public string? Especialidad1 { get; set; }
        public string? Especialidad2 { get; set; }
        public string? Especialidad3 { get; set; }
        public string? Indicaciones { get; set; }
        public string? Presentacion { get; set; }
        public string? FormaFarmaceutica { get; set; }
        public string? Enfermedades { get; set; }
        public string? Categoria { get; set; }
        public string? ModoUso { get; set; }
        public string? Precauciones { get; set; }
        public string? Observaciones { get; set; }
    }

    /// <summary>Fila del Excel de importación.</summary>
    public class ListaPrecioImportFila : ListaPrecioReq
    {
        public int? Fila { get; set; }
        public int? Id { get; set; }
        /// <summary>
        /// Columna ENVIAR A SEDES del Excel: nombres de sedes separados por coma (p. ej. "TACNA, PUNO") o "TODAS".
        /// El producto se agrega a esas sedes (no se quita de las que ya lo tienen).
        /// </summary>
        public string? EnviarSedes { get; set; }
        /// <summary>
        /// Columna QUITAR DE SEDES: mismas reglas que ENVIAR A SEDES. El producto deja de verse en esas sedes
        /// (no se borra y CENTRAL lo sigue viendo). Se aplica después de los envíos.
        /// </summary>
        public string? QuitarSedes { get; set; }
    }

    /// <summary>Importación masiva desde Excel.</summary>
    public class ListaPrecioImportReq
    {
        public List<ListaPrecioImportFila> Filas { get; set; } = new();
        /// <summary>Sede cuyos precios se cargan. Sin sede, se cambia el precio general.</summary>
        public int? SedeId { get; set; }
        /// <summary>true: los precios valen para todas las sedes (se quitan los precios propios).</summary>
        public bool TodasLasSedes { get; set; }
    }

    /// <summary>Sede a la que se pueden enviar productos (todas menos CENTRAL), y si el producto ya está en ella.</summary>
    public record SedeProductoRes(int Id, string Nombre, bool Tiene);

    /// <summary>Sedes donde debe verse el producto (además de CENTRAL). Reemplaza las que tenía.</summary>
    public class SedesProductoReq
    {
        public List<int> SedeIds { get; set; } = new();
    }

    /// <summary>Cantidad de productos por especialidad.</summary>
    public record EspecialidadConteoRes(string Especialidad, int Total);

    /// <summary>Resultado de la importación desde Excel.</summary>
    public record ListaPrecioImportRes(int Creados, int Actualizados, int SinCambios, List<string> Errores, string Message, int EnviosASedes = 0, int QuitadosDeSedes = 0);
}

namespace Proy_back_QBD.Dto.ListaPrecios
{
    /// <summary>Médico del directorio (todas las sedes) para el selector de Lista de Precios.</summary>
    public class MedicoAsignableRes
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string? Cmp { get; set; }
        public int SedeId { get; set; }
        public string? Sede { get; set; }
        public string? Especialidad { get; set; }
    }

    /// <summary>Médico asignado a un producto de la Lista de Precios.</summary>
    public class ProductoMedicoRes
    {
        public int ProductoId { get; set; }
        public int MedicoId { get; set; }
        public string Nombre { get; set; } = "";
        public string? Cmp { get; set; }
        public string? Sede { get; set; }
        public DateTime FechaCreacion { get; set; }
    }

    /// <summary>Médicos a asignar a un producto (se agregan a los que ya tenga).</summary>
    public class ProductoMedicosAsignarReq
    {
        public List<int> MedicoIds { get; set; } = new();
    }
}
