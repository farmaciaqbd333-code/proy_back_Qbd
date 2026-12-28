using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Services;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.AppMedico;
using Proy_back_QBD.Integraciones;
using Proy_back_QBD.Models;
using Proy_back_QBD.Models.AppMedico;
using Proy_back_QBD.Security;

namespace Proy_back_QBD.Services.AppMedico
{
    /// <summary>Sesión de un médico tomada de su token.</summary>
    public readonly record struct SesionMedico(int AccesoId, int Version);

    public interface IAppMedicoService
    {
        // Médico (app móvil)
        Task<MedicoLoginRes> Login(MedicoLoginReq request);
        Task<MedicoPerfilRes> Perfil(SesionMedico sesion);
        Task<MedicoPerfilRes> EditarPerfil(SesionMedico sesion, MedicoPerfilEditarReq request);
        Task<MedicoPerfilRes> SubirFoto(SesionMedico sesion, byte[]? foto, CancellationToken ct = default);
        Task<MedicoPerfilRes> QuitarFoto(SesionMedico sesion);
        Task<MedicoLoginRes> CambiarContrasena(SesionMedico sesion, MedicoCambiarContrasenaReq request);
        Task<CatalogoRes> Catalogo(SesionMedico sesion, string? search, string? especialidad, string? categoria, bool soloFavoritos, int pagina, int tamano, bool soloAsignados = false, int? sedeId = null);
        Task<List<string>> EspecialidadesCatalogo(SesionMedico sesion);
        Task MarcarFavorito(SesionMedico sesion, int productoId, bool favorito);
        Task<List<MedicoSedeRes>> Sedes(SesionMedico sesion);
        Task<List<PacienteBusquedaRes>> BuscarPacientes(SesionMedico sesion, PacienteBuscarReq request);
        Task<PacienteDniRes> ConsultarDni(SesionMedico sesion, PacienteDniReq request, CancellationToken ct = default);
        Task<PedidoMedicoRes> CrearPedido(SesionMedico sesion, PedidoMedicoCreateReq request);
        Task<Dictionary<int, string>> ProductosPermitidos(SesionMedico sesion, List<int> ids);
        Task<List<PedidoMedicoRes>> MisPedidos(SesionMedico sesion);
        Task<PedidoMedicoRes> MiPedido(SesionMedico sesion, int id);
        Task<PedidoMedicoRes> AnularMiPedido(SesionMedico sesion, int id);

        // Personal QBD (sistema web)
        Task<MedicoAccesoAsignarRes> AsignarAcceso(int medicoId, string? contrasena, int usuarioId);
        Task CambiarActivoAcceso(int medicoId, bool activo, int usuarioId);
        Task<List<MedicoAccesoEstadoRes>> Accesos();
        Task<List<PedidoMedicoRes>> ListarPedidos(int? sedeId, string? estado, int? dias);
        Task<int> ContarPendientes(int? sedeId);
        Task<PedidoMedicoRes> CambiarEstado(int id, PedidoMedicoEstadoReq request, int usuarioId);
        Task<PacienteDelMedicoRes> PacienteDelMedico(int pedidoMedicoId, int sedeId, int usuarioId);
    }

    /// <summary>Excepción que el middleware traduce a 401 (sesión del médico no válida).</summary>
    public class NoAutorizadoException : Exception
    {
        public NoAutorizadoException(string message) : base(message) { }
    }

    public class AppMedicoService : IAppMedicoService
    {
        private readonly ApiContext _context;
        private readonly string _secreto;
        private readonly IAlmacenamientoArchivos? _almacenamiento;
        private readonly ILogger<AppMedicoService>? _logger;
        private readonly IConsultaDocumentos? _documentos;
        private readonly ILimiteConsultas? _limite;

        public AppMedicoService(ApiContext context, IOptions<JwtOptions> jwt,
            IAlmacenamientoArchivos? almacenamiento = null, ILogger<AppMedicoService>? logger = null,
            IConsultaDocumentos? documentos = null, ILimiteConsultas? limite = null)
        {
            _documentos = documentos;
            _limite = limite;
            _context = context;
            _almacenamiento = almacenamiento;
            _logger = logger;
            _secreto = jwt.Value.Secret;
        }

        private static DateTime Ahora() => EstadoTurno.AhoraLima();

        // ===================== Datos del médico =====================

        /// <summary>Filas del directorio (una por sede) con ese CMP, la más antigua primero.</summary>
        private async Task<List<FilaMedicoCmp>> FilasDelCmp(string cmpNormal)
        {
            if (cmpNormal.Length == 0) return new();
            var filas = await AppMedicoConsultas.FilasDelCmp(_context, cmpNormal).ToListAsync();
            return filas.Where(f => AppMedicoReglas.NormalizarCmp(f.Cmp) == cmpNormal).OrderBy(f => f.Id).ToList();
        }

        private async Task<MedicoAcceso> Sesion(SesionMedico sesion)
        {
            var acceso = await _context.Set<MedicoAcceso>().FirstOrDefaultAsync(a => a.Id == sesion.AccesoId);
            if (acceso == null || !acceso.Activo || acceso.VersionToken != sesion.Version)
                throw new NoAutorizadoException("Tu sesión ya no es válida. Vuelve a iniciar sesión.");
            return acceso;
        }

        private async Task<(MedicoAcceso Acceso, List<FilaMedicoCmp> Filas)> SesionConFilas(SesionMedico sesion)
        {
            var acceso = await Sesion(sesion);
            var filas = await FilasDelCmp(acceso.Cmp);
            if (filas.Count == 0)
                throw new NoAutorizadoException("Tu CMP o código ya no figura en el directorio de QBD.");
            return (acceso, filas);
        }

        /// <summary>Códigos de especialidad de los productos activos asignados al médico (más usados primero).</summary>
        private async Task<List<string>> CodigosEspecialidadLista(string cmpNormal)
        {
            var asignados = (await ProductosAsignados(cmpNormal)).ToList();
            var filas = await _context.ListaPrecios.AsNoTracking().Where(p => p.Activo && asignados.Contains(p.Id))
                .Select(p => new { p.Especialidad1, p.Especialidad2, p.Especialidad3 }).ToListAsync();
            return filas.SelectMany(f => new[] { f.Especialidad1, f.Especialidad2, f.Especialidad3 })
                .Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e!.Trim())
                .GroupBy(e => e).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        }

        private async Task<MedicoPerfilRes> ArmarPerfil(MedicoAcceso acceso, List<FilaMedicoCmp> filas)
        {
            var principal = filas[0];
            var telefonos = await PersonasDe(filas).Select(p => p.Telefono).ToListAsync();
            return new MedicoPerfilRes
            {
                Cmp = acceso.Cmp,
                Tipo = principal.Tipo,
                MedicoId = principal.Id,
                Nombre = (principal.Nombre ?? "").Trim(),
                Especialidad = principal.Especialidad,
                EspecialidadesSugeridas = AppMedicoReglas.EspecialidadesSugeridas(principal.Especialidad, await CodigosEspecialidadLista(acceso.Cmp)),
                SedeId = principal.SedeId > 0 ? principal.SedeId : null,
                DebeCambiarContrasena = acceso.DebeCambiar,
                FotoUrl = acceso.FotoUrl,
                Telefono = telefonos.Select(AppMedicoReglas.Limpiar).FirstOrDefault(t => t != null),
                Correo = acceso.Correo,
                Consultorio = acceso.Consultorio,
                Presentacion = acceso.Presentacion,
            };
        }

        private IQueryable<Persona> PersonasDe(List<FilaMedicoCmp> filas) =>
            AppMedicoConsultas.PersonasDeMedicos(_context, filas.Select(f => f.Id).ToList());

        private async Task<MedicoLoginRes> RespuestaLogin(MedicoAcceso acceso, List<FilaMedicoCmp> filas)
        {
            var perfil = await ArmarPerfil(acceso, filas);
            var (token, expira) = AppMedicoTokens.Generar(acceso.Id, acceso.Cmp, acceso.VersionToken, perfil.Nombre, _secreto);
            return new MedicoLoginRes { Token = token, Expira = expira, Medico = perfil };
        }

        // ===================== Login y contraseña =====================

        public async Task<MedicoLoginRes> Login(MedicoLoginReq request)
        {
            const string incorrecto = "CMP / código o contraseña incorrectos.";
            var cmp = AppMedicoReglas.NormalizarCmp(request?.Cmp);
            if (cmp.Length == 0 || string.IsNullOrWhiteSpace(request?.Contrasena))
                throw new BadRequestException("Ingresa tu CMP (o el código de tu clínica) y tu contraseña.");

            var acceso = await _context.Set<MedicoAcceso>().FirstOrDefaultAsync(a => a.Cmp == cmp);
            if (acceso == null) throw new NoAutorizadoException(incorrecto);

            var ahora = Ahora();
            if (acceso.BloqueadoHasta != null && acceso.BloqueadoHasta > ahora)
                throw new NoAutorizadoException("Demasiados intentos fallidos. Intenta de nuevo en unos minutos.");

            if (!AppMedicoReglas.Verificar(request!.Contrasena, acceso.ContrasenaHash))
            {
                acceso.IntentosFallidos++;
                if (acceso.IntentosFallidos >= AppMedicoReglas.MaxIntentos)
                {
                    acceso.BloqueadoHasta = ahora.Add(AppMedicoReglas.Bloqueo);
                    acceso.IntentosFallidos = 0;
                }
                await _context.SaveChangesAsync();
                throw new NoAutorizadoException(incorrecto);
            }

            if (!acceso.Activo)
                throw new NoAutorizadoException("Tu acceso a la app está desactivado. Comunícate con QBD.");

            var filas = await FilasDelCmp(cmp);
            if (filas.Count == 0)
                throw new NoAutorizadoException("Tu CMP o código no figura en el directorio de QBD.");

            acceso.IntentosFallidos = 0;
            acceso.BloqueadoHasta = null;
            acceso.UltimoIngreso = ahora;
            await _context.SaveChangesAsync();

            return await RespuestaLogin(acceso, filas);
        }

        public async Task<MedicoPerfilRes> Perfil(SesionMedico sesion)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            return await ArmarPerfil(acceso, filas);
        }

        /// <summary>El médico edita sus datos de contacto. Nombre, CMP y especialidad los administra QBD.</summary>
        public async Task<MedicoPerfilRes> EditarPerfil(SesionMedico sesion, MedicoPerfilEditarReq request)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            var telefono = AppMedicoReglas.Limpiar(request?.Telefono);
            var correo = AppMedicoReglas.Limpiar(request?.Correo)?.ToLowerInvariant();
            var consultorio = AppMedicoReglas.Limpiar(request?.Consultorio);
            var presentacion = AppMedicoReglas.Limpiar(request?.Presentacion);

            var personas = await PersonasDe(filas).ToListAsync();
            var telefonoActual = personas.Select(p => AppMedicoReglas.Limpiar(p.Telefono)).FirstOrDefault(t => t != null);
            // Si no lo tocó se acepta como esté en el directorio (hay teléfonos antiguos con otro formato)
            var cambiaTelefono = telefono != telefonoActual;
            if (cambiaTelefono && telefono == null)
                throw new BadRequestException("El teléfono no puede quedar vacío: QBD lo usa para coordinar tus pedidos.");
            if (cambiaTelefono && !AppMedicoReglas.TelefonoValido(telefono!))
                throw new BadRequestException("El teléfono no es válido. Ejemplo: 987654321.");
            if (correo != null && !AppMedicoReglas.CorreoValido(correo))
                throw new BadRequestException("El correo no es válido.");
            if (consultorio?.Length > AppMedicoReglas.MaxConsultorio)
                throw new BadRequestException($"El consultorio no puede pasar de {AppMedicoReglas.MaxConsultorio} caracteres.");
            if (presentacion?.Length > AppMedicoReglas.MaxPresentacion)
                throw new BadRequestException($"La presentación no puede pasar de {AppMedicoReglas.MaxPresentacion} caracteres.");

            // El mismo médico puede tener una persona distinta en cada sede: todas quedan con el mismo teléfono
            if (cambiaTelefono) foreach (var persona in personas) persona.Telefono = telefono;
            acceso.Correo = correo;
            acceso.Consultorio = consultorio;
            acceso.Presentacion = presentacion;
            acceso.FechaModificacion = Ahora();
            acceso.ModificadorId = null;
            await _context.SaveChangesAsync();
            return await ArmarPerfil(acceso, filas);
        }

        /// <summary>Pone o cambia la foto. Se guarda en S3, igual que las imágenes de los pedidos.</summary>
        public async Task<MedicoPerfilRes> SubirFoto(SesionMedico sesion, byte[]? foto, CancellationToken ct = default)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            if (foto == null || foto.Length == 0) throw new BadRequestException("No llegó ninguna foto.");
            if (foto.Length > AppMedicoReglas.MaxBytesFoto)
                throw new BadRequestException($"La foto supera el máximo de {AppMedicoReglas.MaxBytesFoto / 1024 / 1024} MB.");
            var tipo = AppMedicoReglas.TipoDeFoto(foto)
                ?? throw new BadRequestException("El archivo no es una foto válida. Usa JPG, PNG o WEBP.");

            const string fallo = "No se pudo guardar la foto. Intenta de nuevo más tarde.";
            if (_almacenamiento?.EstaConfigurado != true)
            {
                _logger?.LogError("Foto de médico: el almacenamiento S3 no está configurado.");
                throw new ServerException(fallo, new InvalidOperationException("Almacenamiento no configurado."));
            }

            // Nombre al azar: la URL es pública y no debe revelar ni permitir adivinar el CMP
            ArchivoSubido subida;
            try
            {
                using var contenido = new MemoryStream(foto, writable: false);
                subida = await _almacenamiento.SubirAsync(contenido, $"medicos/{Guid.NewGuid():N}{tipo.Extension}", tipo.ContentType, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new ServerException(fallo, ex);
            }

            var anterior = acceso.FotoKey;
            acceso.FotoUrl = subida.Url;
            acceso.FotoKey = subida.Key;
            acceso.FechaModificacion = Ahora();
            acceso.ModificadorId = null;
            try
            {
                await _context.SaveChangesAsync(CancellationToken.None);
            }
            catch
            {
                await BorrarFoto(subida.Key); // no quedó enlazada a nadie
                throw;
            }
            await BorrarFoto(anterior);
            return await ArmarPerfil(acceso, filas);
        }

        public async Task<MedicoPerfilRes> QuitarFoto(SesionMedico sesion)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            var anterior = acceso.FotoKey;
            if (acceso.FotoUrl != null || anterior != null)
            {
                acceso.FotoUrl = null;
                acceso.FotoKey = null;
                acceso.FechaModificacion = Ahora();
                acceso.ModificadorId = null;
                await _context.SaveChangesAsync();
                await BorrarFoto(anterior);
            }
            return await ArmarPerfil(acceso, filas);
        }

        /// <summary>Borra el archivo de S3. Si falla solo se registra: el perfil ya no lo muestra.</summary>
        private async Task BorrarFoto(string? key)
        {
            if (string.IsNullOrEmpty(key) || _almacenamiento?.EstaConfigurado != true) return;
            try { await _almacenamiento.EliminarAsync(key); }
            catch (Exception ex) { _logger?.LogWarning(ex, "No se pudo borrar la foto de médico {Key}", key); }
        }

        public async Task<MedicoLoginRes> CambiarContrasena(SesionMedico sesion, MedicoCambiarContrasenaReq request)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            if (!AppMedicoReglas.Verificar(request?.Actual, acceso.ContrasenaHash))
                throw new BadRequestException("La contraseña actual no es correcta.");
            var error = AppMedicoReglas.ValidarContrasena(request?.Nueva);
            if (error != null) throw new BadRequestException(error);
            if (request!.Nueva!.Trim() == request.Actual!.Trim())
                throw new BadRequestException("La contraseña nueva debe ser distinta de la actual.");

            acceso.ContrasenaHash = AppMedicoReglas.Hashear(request.Nueva);
            acceso.DebeCambiar = false;
            acceso.VersionToken++; // cierra la sesión en otros teléfonos
            acceso.FechaModificacion = Ahora();
            acceso.ModificadorId = null;
            await _context.SaveChangesAsync();

            return await RespuestaLogin(acceso, filas);
        }

        // ===================== Catálogo =====================

        public async Task<CatalogoRes> Catalogo(SesionMedico sesion, string? search, string? especialidad, string? categoria,
            bool soloFavoritos, int pagina, int tamano, bool soloAsignados = false, int? sedeId = null)
        {
            var acceso = await Sesion(sesion);
            // Precios de la sede elegida; si no eligió, los de su sede principal (la primera del directorio)
            if (sedeId is not > 0) sedeId = (await FilasDelCmp(acceso.Cmp)).Select(f => (int?)f.SedeId).FirstOrDefault();
            pagina = Math.Max(1, pagina);
            tamano = tamano <= 0 ? 50 : Math.Min(tamano, 200);

            var favoritos = (await _context.Set<MedicoProductoFavorito>().AsNoTracking()
                .Where(f => f.Cmp == acceso.Cmp).Select(f => f.ListaPrecioId).ToListAsync()).ToHashSet();
            var asignados = await ProductosAsignados(acceso.Cmp, sedeId);

            // El médico SOLO ve los productos que QBD le asignó en Lista de Precios.
            // soloAsignados se mantiene en la firma por compatibilidad, pero ya siempre se aplica.
            var soloIds = new HashSet<int>(asignados);
            if (soloFavoritos) soloIds.IntersectWith(favoritos);

            var query = AppMedicoConsultas.Catalogo(_context, search, especialidad, categoria, soloIds);

            int total = await query.CountAsync();
            var filas = await query.OrderBy(p => p.Producto).ThenBy(p => p.Id)
                .Skip((pagina - 1) * tamano).Take(tamano).ToListAsync();
            await PreciosPorSede.Aplicar(_context, filas, sedeId);

            return new CatalogoRes
            {
                Total = total,
                Pagina = pagina,
                TamanoPagina = tamano,
                Items = filas.Select(p => AItem(p, favoritos.Contains(p.Id), asignados.Contains(p.Id))).ToList(),
            };
        }

        /// <summary>
        /// Productos que QBD le asignó al médico desde Lista de Precios: por su CMP o por cualquiera
        /// de sus filas del directorio (una por sede).
        /// Con <paramref name="sedeId"/>: solo lo asignado EN ESA SEDE (a una fila del médico de esa sede) y que la
        /// sede tiene en su lista. Cada sede asigna sus productos a sus médicos.
        /// </summary>
        private async Task<HashSet<int>> ProductosAsignados(string cmpNormal, int? sedeId = null)
        {
            var filas = await FilasDelCmp(cmpNormal);
            var asignaciones = _context.Set<MedicoProductoAsignado>().AsNoTracking();
            if (sedeId is not > 0)
            {
                var filaIds = filas.Select(f => f.Id).ToList();
                return (await asignaciones
                    .Where(a => a.Cmp == cmpNormal || filaIds.Contains(a.MedicoId))
                    .Select(a => a.ListaPrecioId).Distinct().ToListAsync()).ToHashSet();
            }

            var idsSede = filas.Where(f => f.SedeId == sedeId).Select(f => f.Id).ToList();
            var ids = await (
                from a in asignaciones
                join m in _context.Medicos.AsNoTracking() on (int?)a.MedicoId equals m.Id
                where m.SedeId == sedeId && (idsSede.Contains(a.MedicoId) || a.Cmp == cmpNormal)
                select a.ListaPrecioId).Distinct().ToListAsync();
            var resultado = ids.ToHashSet();
            if (await PreciosPorSede.SoloProductosEnviados(_context, sedeId))
            {
                var enLaSede = await _context.ListaPreciosDisponible.AsNoTracking()
                    .Where(d => d.SedeId == sedeId && ids.Contains(d.ListaPrecioId))
                    .Select(d => d.ListaPrecioId).ToListAsync();
                resultado.IntersectWith(enLaSede);
            }
            return resultado;
        }

        private static CatalogoItemRes AItem(ListaPrecio p, bool favorito, bool asignado = false) => new()
        {
            Id = p.Id,
            Codigo = p.CodigoA,
            Producto = p.Producto,
            Ifas = p.Ifas,
            FormaFarmaceutica = p.FormaFarmaceutica,
            Enfermedades = p.Enfermedades,
            Indicaciones = p.Indicaciones,
            Presentacion = p.Presentacion,
            Categoria = p.Categoria,
            Especialidades = new[] { p.Especialidad1, p.Especialidad2, p.Especialidad3 }
                .Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e!.Trim()).ToList(),
            Precio = p.PrecioA, // el médico ve la Lista A (MED)
            Favorito = favorito,
            Asignado = asignado,
        };

        public async Task<List<string>> EspecialidadesCatalogo(SesionMedico sesion)
        {
            var acceso = await Sesion(sesion);
            return await CodigosEspecialidadLista(acceso.Cmp);
        }

        public async Task MarcarFavorito(SesionMedico sesion, int productoId, bool favorito)
        {
            var acceso = await Sesion(sesion);
            var set = _context.Set<MedicoProductoFavorito>();
            var existente = await set.FirstOrDefaultAsync(f => f.Cmp == acceso.Cmp && f.ListaPrecioId == productoId);
            if (favorito && existente == null)
            {
                if (!await _context.ListaPrecios.AnyAsync(p => p.Id == productoId && p.Activo)
                    || !(await ProductosAsignados(acceso.Cmp)).Contains(productoId))
                    throw new NotFoundException("El producto no existe o ya no está en la lista.");
                set.Add(new MedicoProductoFavorito { Cmp = acceso.Cmp, ListaPrecioId = productoId, FechaCreacion = Ahora() });
                await _context.SaveChangesAsync();
            }
            else if (!favorito && existente != null)
            {
                set.Remove(existente);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<List<MedicoSedeRes>> Sedes(SesionMedico sesion)
        {
            var (_, filas) = await SesionConFilas(sesion);
            var registradas = filas.Select(f => f.SedeId).ToHashSet();
            var sedes = await _context.Sedes.AsNoTracking().OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.Nombre }).ToListAsync();
            return sedes
                .Select(s => new MedicoSedeRes { Id = s.Id, Nombre = (s.Nombre ?? $"Sede {s.Id}").Trim(), Registrado = registradas.Contains(s.Id) })
                .OrderByDescending(s => s.Registrado).ThenBy(s => s.Id)
                .ToList();
        }

        // ===================== Pacientes =====================

        /// <summary>El médico solo consulta pacientes de las sedes donde está registrado.</summary>
        private static void ExigirSedePropia(List<FilaMedicoCmp> filas, int sedeId)
        {
            if (sedeId <= 0 || filas.All(f => f.SedeId != sedeId))
                throw new BadRequestException("Solo puedes buscar pacientes de las sedes donde estás registrado.");
        }

        private void ExigirLimite(string consulta, MedicoAcceso acceso)
        {
            if (_limite?.Permitir($"{consulta}:m:{acceso.Id}") == false)
                throw new BadRequestException("Demasiadas búsquedas seguidas. Espera un minuto e intenta de nuevo.");
        }

        private static PacienteBusquedaRes APaciente(FilaPaciente p) =>
            new() { Id = p.Id, Nombre = p.Nombre.Trim(), Documento = AppMedicoReglas.OcultarDocumento(p.Dni) };

        /// <summary>
        /// Pacientes de una sede del médico, por nombre o documento completo. Pocos resultados y sin teléfono,
        /// dirección ni documento entero: no sirve para descargar el padrón de la sede.
        /// </summary>
        public async Task<List<PacienteBusquedaRes>> BuscarPacientes(SesionMedico sesion, PacienteBuscarReq request)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            var sedeId = request?.SedeId ?? 0;
            ExigirSedePropia(filas, sedeId);

            var texto = AppMedicoReglas.Limpiar(request?.Texto) ?? "";
            string? documento = null;
            var palabras = Array.Empty<string>();
            if (texto.Any(char.IsAsciiDigit))
            {
                documento = texto.Replace(" ", "");
                if (!AppMedicoReglas.DocumentoValido(documento))
                    throw new BadRequestException("Para buscar por documento, escríbelo completo (DNI: 8 dígitos).");
            }
            else
            {
                palabras = AppMedicoReglas.SinTildes(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(6).ToArray();
                if (palabras.Sum(p => p.Length) < AppMedicoReglas.MinBusquedaPaciente)
                    throw new BadRequestException($"Escribe al menos {AppMedicoReglas.MinBusquedaPaciente} letras del nombre.");
            }
            ExigirLimite("pac", acceso);

            var pacientes = await AppMedicoConsultas.Pacientes(_context, sedeId, documento, palabras)
                .Take(AppMedicoReglas.MaxPacientes).ToListAsync();
            return pacientes.Select(APaciente).ToList();
        }

        /// <summary>
        /// Nombre de un paciente nuevo por su DNI: primero entre los pacientes de la sede (si es una sede del médico)
        /// y, si no está, en RENIEC. Solo devuelve el nombre.
        /// </summary>
        public async Task<PacienteDniRes> ConsultarDni(SesionMedico sesion, PacienteDniReq request, CancellationToken ct = default)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            var dni = AppMedicoReglas.Limpiar(request?.Dni);
            if (!AppMedicoReglas.DniValido(dni)) throw new BadRequestException("El DNI debe tener 8 dígitos.");
            ExigirLimite("dni", acceso);

            var sedeId = request!.SedeId;
            if (filas.Any(f => f.SedeId == sedeId))
            {
                var registrado = await AppMedicoConsultas.Pacientes(_context, sedeId, dni, Array.Empty<string>()).FirstOrDefaultAsync(ct);
                if (registrado != null)
                    return new PacienteDniRes { Nombre = registrado.Nombre.Trim(), Paciente = APaciente(registrado) };
            }

            const string fallo = "No se pudo consultar RENIEC en este momento. Escribe el nombre del paciente.";
            if (_documentos?.EstaConfigurado != true)
            {
                _logger?.LogError("Consulta de DNI (app de médicos) no configurada: falta la variable PERUDEVS_API_KEY.");
                throw new ServerException(fallo, new InvalidOperationException("PeruDevs no configurado."));
            }
            RespuestaDocumento respuesta;
            try
            {
                respuesta = await _documentos.ConsultarDniAsync(dni!, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                throw new ServerException(fallo, ex);
            }
            var status = (int)respuesta.Status;
            if (status is 401 or 403 or 429 or >= 500)
                throw new ServerException(fallo, new InvalidOperationException($"PeruDevs respondió {status}."));
            var nombre = AppMedicoReglas.NombreDeReniec(respuesta.Json)
                ?? throw new NotFoundException("No se encontró ese DNI en RENIEC. Revísalo o escribe el nombre.");
            return new PacienteDniRes { Nombre = nombre };
        }

        // ===================== Pedidos del médico =====================

        /// <summary>Nombre de los productos activos que QBD asignó al médico (en cualquier sede), de los pedidos.</summary>
        public async Task<Dictionary<int, string>> ProductosPermitidos(SesionMedico sesion, List<int> ids)
        {
            var acceso = await Sesion(sesion);
            var asignados = await ProductosAsignados(acceso.Cmp);
            var validos = ids.Where(asignados.Contains).ToList();
            return await _context.ListaPrecios.AsNoTracking().Where(p => validos.Contains(p.Id) && p.Activo)
                .ToDictionaryAsync(p => p.Id, p => p.Producto);
        }

        public async Task<PedidoMedicoRes> CrearPedido(SesionMedico sesion, PedidoMedicoCreateReq request)
        {
            var (acceso, filas) = await SesionConFilas(sesion);
            if (request?.Items == null || request.Items.Count == 0)
                throw new BadRequestException("El pedido no tiene productos.");
            if (request.Items.Count > AppMedicoReglas.MaxItemsPorPedido)
                throw new BadRequestException($"Un pedido puede tener como máximo {AppMedicoReglas.MaxItemsPorPedido} productos.");
            if (request.Items.Any(i => i.Cantidad < 1 || i.Cantidad > AppMedicoReglas.MaxCantidad))
                throw new BadRequestException($"La cantidad de cada producto debe estar entre 1 y {AppMedicoReglas.MaxCantidad}.");
            if (request.Items.Any(i => (i.Observacion?.Length ?? 0) > 500))
                throw new BadRequestException("La observación de un producto no puede pasar de 500 caracteres.");
            if ((request.Observacion?.Length ?? 0) > 1000)
                throw new BadRequestException("La observación del pedido no puede pasar de 1000 caracteres.");

            var nombrePaciente = string.IsNullOrWhiteSpace(request.PacienteNombre) ? null : request.PacienteNombre.Trim();
            if ((nombrePaciente?.Length ?? 0) > 200)
                throw new BadRequestException("El nombre del paciente es demasiado largo.");
            var dni = string.IsNullOrWhiteSpace(request.PacienteDni) ? null : request.PacienteDni.Trim();
            if (dni != null && !AppMedicoReglas.DocumentoValido(dni))
                throw new BadRequestException("El documento del paciente debe tener entre 8 y 12 letras o números (DNI: 8 dígitos).");

            int sedeId = request.SedeId ?? filas[0].SedeId;
            if (!await _context.Sedes.AnyAsync(s => s.Id == sedeId))
                throw new BadRequestException("Elige una sede válida.");
            var medicoId = (filas.FirstOrDefault(f => f.SedeId == sedeId) ?? filas[0]).Id;
            if (request.PacienteId is > 0)
            {
                // Paciente elegido de la lista: nombre y documento salen de la base, no de la app
                ExigirSedePropia(filas, sedeId);
                var elegido = await AppMedicoConsultas.Pacientes(_context, sedeId, null, Array.Empty<string>(), request.PacienteId).FirstOrDefaultAsync()
                    ?? throw new BadRequestException("Ese paciente no está registrado en la sede del pedido. Búscalo de nuevo.");
                nombrePaciente = elegido.Nombre.Trim();
                if (nombrePaciente.Length > 200) nombrePaciente = nombrePaciente[..200];
                dni = AppMedicoReglas.Limpiar(elegido.Dni);
                if (dni?.Length > 12) dni = null; // no entra en pedidos_medico.paciente_dni
            }

            // Precios SIEMPRE desde la base (Lista A de la sede del pedido), nunca desde la app
            // Solo productos asignados al médico: uno quitado de su lista cuenta como "no disponible"
            var ids = request.Items.Where(i => i.FormulaManual == null).Select(i => i.ProductoId).Distinct().ToList();
            var asignados = (await ProductosAsignados(acceso.Cmp, sedeId)).ToList();
            var productos = await _context.ListaPrecios.AsNoTracking()
                .Where(p => ids.Contains(p.Id) && p.Activo && asignados.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            await PreciosPorSede.Aplicar(_context, productos.Values.ToList(), sedeId); // precio de la sede del pedido
            var faltan = ids.Where(id => !productos.ContainsKey(id)).ToList();
            if (faltan.Count > 0)
                throw new BadRequestException("Algunos productos ya no están disponibles. Actualiza el catálogo y vuelve a intentar.");

            var ahora = Ahora();
            var pedido = new PedidoMedico
            {
                MedicoId = medicoId,
                Cmp = acceso.Cmp,
                SedeId = sedeId,
                PacienteNombre = nombrePaciente,
                PacienteDni = dni,
                Observacion = string.IsNullOrWhiteSpace(request.Observacion) ? null : request.Observacion.Trim(),
                Estado = EstadosPedidoMedico.Pendiente,
                FechaCreacion = ahora,
                FechaModificacion = ahora,
            };
            foreach (var item in request.Items)
            {
                if (item.FormulaManual != null)
                {
                    pedido.Detalles.Add(new PedidoMedicoDetalle
                    {
                        Producto = item.FormulaManual,
                        Cantidad = item.Cantidad,
                        Observacion = AppMedicoReglas.Limpiar(item.Observacion),
                    });
                    continue;
                }
                var p = productos[item.ProductoId];
                var precio = p.PrecioA ?? 0m;
                pedido.Detalles.Add(new PedidoMedicoDetalle
                {
                    ListaPrecioId = p.Id,
                    Codigo = p.CodigoA,
                    Producto = p.Producto,
                    Cantidad = item.Cantidad,
                    PrecioUnitario = precio,
                    Subtotal = precio * item.Cantidad,
                    Observacion = string.IsNullOrWhiteSpace(item.Observacion) ? null : item.Observacion.Trim(),
                });
            }
            pedido.Total = pedido.Detalles.Sum(d => d.Subtotal);

            _context.Set<PedidoMedico>().Add(pedido);
            await _context.SaveChangesAsync();
            return await Detalle(pedido.Id);
        }

        public async Task<List<PedidoMedicoRes>> MisPedidos(SesionMedico sesion)
        {
            var acceso = await Sesion(sesion);
            return await Listar(_context.Set<PedidoMedico>().Where(p => p.Cmp == acceso.Cmp), conDetalles: true, limite: 200);
        }

        public async Task<PedidoMedicoRes> MiPedido(SesionMedico sesion, int id)
        {
            var acceso = await Sesion(sesion);
            if (!await _context.Set<PedidoMedico>().AnyAsync(p => p.Id == id && p.Cmp == acceso.Cmp))
                throw new NotFoundException("No se encontró el pedido.");
            return await Detalle(id);
        }

        public async Task<PedidoMedicoRes> AnularMiPedido(SesionMedico sesion, int id)
        {
            var acceso = await Sesion(sesion);
            var pedido = await _context.Set<PedidoMedico>().FirstOrDefaultAsync(p => p.Id == id && p.Cmp == acceso.Cmp)
                ?? throw new NotFoundException("No se encontró el pedido.");
            if (pedido.Estado != EstadosPedidoMedico.Pendiente)
                throw new BadRequestException("Solo puedes anular un pedido que QBD aún no ha recibido. Comunícate con la farmacia.");
            pedido.Estado = EstadosPedidoMedico.Anulado;
            pedido.Respuesta = "Anulado por el médico.";
            pedido.FechaModificacion = Ahora();
            await _context.SaveChangesAsync();
            return await Detalle(id);
        }

        // ===================== Lectura común =====================

        private async Task<PedidoMedicoRes> Detalle(int id) =>
            (await Listar(_context.Set<PedidoMedico>().Where(p => p.Id == id), conDetalles: true, limite: 1)).FirstOrDefault()
            ?? throw new NotFoundException("No se encontró el pedido.");

        private async Task<List<PedidoMedicoRes>> Listar(IQueryable<PedidoMedico> query, bool conDetalles, int limite)
        {
            var pedidos = await query.AsNoTracking()
                .OrderByDescending(p => p.FechaCreacion).ThenByDescending(p => p.Id)
                .Take(limite)
                .Select(p => new PedidoMedicoRes
                {
                    Id = p.Id,
                    Estado = p.Estado,
                    Respuesta = p.Respuesta,
                    FechaCreacion = p.FechaCreacion,
                    FechaModificacion = p.FechaModificacion,
                    SedeId = p.SedeId,
                    Sede = p.Sede != null ? p.Sede.Nombre : null,
                    SedeWhatsapp = p.Sede != null ? p.Sede.Telefono : null, // se normaliza abajo
                    PacienteNombre = p.PacienteNombre,
                    PacienteDni = p.PacienteDni,
                    Observacion = p.Observacion,
                    Total = p.Total,
                    CantidadItems = p.Detalles.Count,
                    PedidoId = p.PedidoId,
                    MedicoId = p.MedicoId,
                    Cmp = p.Cmp,
                    Medico = p.Medico != null && p.Medico.Persona != null ? p.Medico.Persona.NombreCompleto : null,
                    Especialidad = p.Medico != null && p.Medico.Especialidad != null ? p.Medico.Especialidad.Nombre : null,
                })
                .ToListAsync();

            foreach (var p in pedidos) p.SedeWhatsapp = WhatsappUtil.Normalizar(p.SedeWhatsapp);

            // Pedidos ya convertidos: el estado lo da el pedido de Gestión de Pedidos (laboratorio, entrega...)
            var enlazados = pedidos.Where(p => p.PedidoId is > 0).Select(p => p.PedidoId!.Value).Distinct().ToList();
            if (enlazados.Count > 0)
            {
                // La clave de pedidos es (id, sede_id): el mismo N° puede existir en varias sedes.
                // Se toma el del mismo médico, luego el de la misma sede y, si aún empatan, el más reciente.
                var reales = (await _context.Pedidos.AsNoTracking()
                    .Where(x => enlazados.Contains(x.Id))
                    .Select(x => new { x.Id, x.Estado, x.SedeId, x.MedicoId, x.FechaCreacion })
                    .ToListAsync())
                    .ToLookup(x => x.Id);
                foreach (var p in pedidos)
                {
                    if (p.PedidoId is not > 0) continue;
                    var real = reales[p.PedidoId.Value]
                        .OrderByDescending(x => x.MedicoId == p.MedicoId)
                        .ThenByDescending(x => x.SedeId == p.SedeId)
                        .ThenByDescending(x => x.FechaCreacion)
                        .FirstOrDefault();
                    if (real == null) continue;
                    p.PedidoEstado = real.Estado;
                    p.Estado = EstadosPedidoMedico.DesdePedido(real.Estado, p.Estado);
                }
            }

            if (conDetalles && pedidos.Count > 0)
            {
                var ids = pedidos.Select(p => p.Id).ToList();
                var detalles = await _context.Set<PedidoMedicoDetalle>().AsNoTracking()
                    .Where(d => ids.Contains(d.PedidoMedicoId))
                    .OrderBy(d => d.Id)
                    .ToListAsync();
                var porPedido = detalles.ToLookup(d => d.PedidoMedicoId);
                foreach (var p in pedidos)
                {
                    p.Detalles = porPedido[p.Id].Select(d => new PedidoMedicoDetalleRes
                    {
                        Id = d.Id,
                        ProductoId = d.ListaPrecioId,
                        Codigo = d.Codigo,
                        Producto = d.Producto,
                        Cantidad = d.Cantidad,
                        PrecioUnitario = d.PrecioUnitario,
                        Subtotal = d.Subtotal,
                        Observacion = d.Observacion,
                    }).ToList();
                }
            }
            foreach (var p in pedidos) p.Medico = p.Medico?.Trim();
            return pedidos;
        }

        // ===================== Personal QBD =====================

        public async Task<MedicoAccesoAsignarRes> AsignarAcceso(int medicoId, string? contrasena, int usuarioId)
        {
            var medico = await _context.Medicos.AsNoTracking().FirstOrDefaultAsync(m => m.Id == medicoId)
                ?? throw new NotFoundException("No se encontró el médico.");
            var cmp = AppMedicoReglas.NormalizarCmp(medico.Cmp);
            if (cmp.Length == 0)
                throw new BadRequestException("No tiene CMP o código registrado: primero complétalo en el directorio.");

            string? temporal = null;
            if (string.IsNullOrWhiteSpace(contrasena))
            {
                temporal = AppMedicoReglas.GenerarTemporal();
                contrasena = temporal;
            }
            var error = AppMedicoReglas.ValidarContrasena(contrasena);
            if (error != null) throw new BadRequestException(error);

            var ahora = Ahora();
            var set = _context.Set<MedicoAcceso>();
            var acceso = await set.FirstOrDefaultAsync(a => a.Cmp == cmp);
            bool nuevo = acceso == null;
            if (acceso == null)
            {
                acceso = new MedicoAcceso { Cmp = cmp, FechaCreacion = ahora, VersionToken = 1 };
                set.Add(acceso);
            }
            else
            {
                acceso.VersionToken++; // cierra las sesiones abiertas con la contraseña anterior
            }
            acceso.ContrasenaHash = AppMedicoReglas.Hashear(contrasena!);
            acceso.Activo = true;
            acceso.DebeCambiar = true;
            acceso.IntentosFallidos = 0;
            acceso.BloqueadoHasta = null;
            acceso.FechaModificacion = ahora;
            acceso.ModificadorId = usuarioId > 0 ? usuarioId : null;
            await _context.SaveChangesAsync();

            return new MedicoAccesoAsignarRes
            {
                Cmp = cmp,
                ContrasenaTemporal = temporal,
                Message = nuevo
                    ? "Acceso a la app creado. El médico deberá cambiar la contraseña al entrar."
                    : "Contraseña restablecida. El médico deberá cambiarla al entrar.",
            };
        }

        public async Task CambiarActivoAcceso(int medicoId, bool activo, int usuarioId)
        {
            var medico = await _context.Medicos.AsNoTracking().FirstOrDefaultAsync(m => m.Id == medicoId)
                ?? throw new NotFoundException("No se encontró el médico.");
            var cmp = AppMedicoReglas.NormalizarCmp(medico.Cmp);
            var acceso = await _context.Set<MedicoAcceso>().FirstOrDefaultAsync(a => a.Cmp == cmp)
                ?? throw new NotFoundException("El médico aún no tiene acceso a la app.");
            if (acceso.Activo == activo) return;
            acceso.Activo = activo;
            if (!activo) acceso.VersionToken++;
            acceso.FechaModificacion = Ahora();
            acceso.ModificadorId = usuarioId > 0 ? usuarioId : null;
            await _context.SaveChangesAsync();
        }

        public Task<List<MedicoAccesoEstadoRes>> Accesos() =>
            _context.Set<MedicoAcceso>().AsNoTracking().OrderBy(a => a.Cmp)
                .Select(a => new MedicoAccesoEstadoRes { Cmp = a.Cmp, Activo = a.Activo, DebeCambiar = a.DebeCambiar, UltimoIngreso = a.UltimoIngreso })
                .ToListAsync();

        public async Task<List<PedidoMedicoRes>> ListarPedidos(int? sedeId, string? estado, int? dias)
        {
            var query = _context.Set<PedidoMedico>().AsQueryable();
            if (sedeId is > 0) query = query.Where(p => p.SedeId == sedeId);
            var e = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim().ToUpperInvariant();
            // Los convertidos toman el estado del pedido real: se filtran después de calcularlo
            if (e != null) query = query.Where(p => p.Estado == e || p.PedidoId != null);
            if (dias is > 0)
            {
                var desde = Ahora().AddDays(-dias.Value);
                query = query.Where(p => p.FechaCreacion >= desde);
            }
            var lista = await Listar(query, conDetalles: true, limite: 500);
            return e == null ? lista : lista.Where(p => p.Estado == e).ToList();
        }

        public Task<int> ContarPendientes(int? sedeId)
        {
            var query = _context.Set<PedidoMedico>().Where(p => p.Estado == EstadosPedidoMedico.Pendiente);
            if (sedeId is > 0) query = query.Where(p => p.SedeId == sedeId);
            return query.CountAsync();
        }

        public async Task<PedidoMedicoRes> CambiarEstado(int id, PedidoMedicoEstadoReq request, int usuarioId)
        {
            var pedido = await _context.Set<PedidoMedico>().FirstOrDefaultAsync(p => p.Id == id)
                ?? throw new NotFoundException("No se encontró el pedido.");
            var estado = request?.Estado?.Trim().ToUpperInvariant();
            if (!EstadosPedidoMedico.EsValido(estado))
                throw new BadRequestException($"Estado no válido. Use: {string.Join(", ", EstadosPedidoMedico.Todos)}.");
            if ((pedido.Estado is EstadosPedidoMedico.Anulado or EstadosPedidoMedico.Entregado) && pedido.Estado != estado)
                throw new BadRequestException($"El pedido ya está {pedido.Estado}: no se puede cambiar de estado.");
            if (estado == EstadosPedidoMedico.Anulado && string.IsNullOrWhiteSpace(request!.Respuesta))
                throw new BadRequestException("Indica el motivo de la anulación (el médico lo verá en la app).");
            if ((request!.Respuesta?.Length ?? 0) > 1000)
                throw new BadRequestException("El mensaje para el médico no puede pasar de 1000 caracteres.");
            if (pedido.PedidoId is > 0 && estado != pedido.Estado)
                throw new BadRequestException($"Este pedido ya es el pedido P{pedido.PedidoId}: su estado avanza desde Gestión de Pedidos.");
            if (request.PedidoId is > 0 && !await _context.Pedidos.AnyAsync(p => p.Id == request.PedidoId))
                throw new BadRequestException("El N° de pedido de Gestión de Pedidos no existe.");
            if (request.PedidoId is > 0 && await _context.Set<PedidoMedico>()
                    .AnyAsync(p => p.PedidoId == request.PedidoId && p.SedeId == pedido.SedeId && p.Id != id)) // mismo N° en otra sede = otro pedido
                throw new BadRequestException($"El pedido P{request.PedidoId} ya está enlazado a otro pedido de médico.");

            pedido.Estado = estado!;
            if (request.Respuesta != null) pedido.Respuesta = string.IsNullOrWhiteSpace(request.Respuesta) ? null : request.Respuesta.Trim();
            if (request.PedidoId is > 0) pedido.PedidoId = request.PedidoId;
            pedido.FechaModificacion = Ahora();
            pedido.ModificadorId = usuarioId > 0 ? usuarioId : null;
            await _context.SaveChangesAsync();
            return await Detalle(id);
        }

        /// <summary>
        /// El paciente del pedido es el propio médico. Busca al médico como paciente de la sede (misma persona
        /// o mismo DNI) y, si no existe, lo registra usando su misma persona.
        /// </summary>
        public async Task<PacienteDelMedicoRes> PacienteDelMedico(int pedidoMedicoId, int sedeId, int usuarioId)
        {
            var pedido = await _context.Set<PedidoMedico>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == pedidoMedicoId)
                ?? throw new NotFoundException("No se encontró el pedido.");
            if (pedido.PedidoId is > 0)
                throw new BadRequestException($"Este pedido ya se convirtió en el pedido P{pedido.PedidoId}.");
            if (pedido.Estado is EstadosPedidoMedico.Anulado or EstadosPedidoMedico.Entregado)
                throw new BadRequestException($"El pedido está {pedido.Estado}: no se puede convertir.");
            if (sedeId <= 0) sedeId = pedido.SedeId ?? 0;
            if (!await _context.Sedes.AnyAsync(s => s.Id == sedeId))
                throw new BadRequestException("Elige una sede válida.");

            var medico = await _context.Medicos.AsNoTracking().Include(m => m.Persona)
                .FirstOrDefaultAsync(m => m.Id == pedido.MedicoId)
                ?? throw new NotFoundException("El médico del pedido ya no está en el directorio.");
            if (medico.PersonaId is not > 0 || medico.Persona == null)
                throw new BadRequestException("El médico no tiene sus datos personales registrados: complétalos en Médicos.");

            var personaId = medico.PersonaId.Value;
            var dni = medico.Persona.Dni?.Trim();
            var paciente = await _context.Pacientes.Include(p => p.Persona)
                .Where(p => p.SedeId == sedeId)
                .Where(p => p.PersonaId == personaId || (!string.IsNullOrEmpty(dni) && p.Persona != null && p.Persona.Dni == dni))
                .OrderBy(p => p.PersonaId == personaId ? 0 : 1).ThenBy(p => p.Id)
                .FirstOrDefaultAsync();

            var creado = false;
            if (paciente == null)
            {
                var autor = usuarioId > 0 ? usuarioId : medico.CreadorId;
                paciente = new Paciente { PersonaId = personaId, SedeId = sedeId, CreadorId = autor, ModificadorId = autor };
                _context.Pacientes.Add(paciente);
                await _context.SaveChangesAsync();
                creado = true;
            }

            return new PacienteDelMedicoRes
            {
                PacienteId = paciente.Id ?? 0,
                Dni = dni,
                Nombre = medico.Persona.NombreCompleto?.Trim(),
                Creado = creado,
                MedicoId = pedido.MedicoId,
                Cmp = pedido.Cmp,
            };
        }
    }
}
