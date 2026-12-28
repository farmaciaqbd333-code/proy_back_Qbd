using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.AppMedico;
using Proy_back_QBD.Integraciones;
using Proy_back_QBD.Models;
using Proy_back_QBD.Models.AppMedico;
using Proy_back_QBD.Security;
using Proy_back_QBD.Services;
using Proy_back_QBD.Services.AppMedico;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>App de médicos: login con CMP, catálogo con precio Lista A y pedidos.</summary>
public class AppMedicoTests
{
    private const string Secreto = "clave-de-pruebas-de-al-menos-32-caracteres!!";

    private static ApiContext Memoria() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static AppMedicoService Servicio(ApiContext ctx) =>
        new(ctx, Options.Create(new JwtOptions { Secret = Secreto }));

    /// <summary>
    /// Directorio: la Dra. Pérez (CMP 091379) está en Central (1) y Puno (2); el Dr. Rojas (CMP 24669) solo en Central.
    /// Lista de precios: 3 productos activos y 1 desactivado.
    /// </summary>
    /// <param name="asignarTodo">
    /// true: QBD ya le asignó a la Dra. Pérez los productos 1, 2 y 3 en CENTRAL y en PUNO, y al Dr. Rojas el 1 y
    /// el 2 en CENTRAL (la app solo muestra y deja pedir lo asignado en la sede del pedido).
    /// PUNO tiene en su lista los productos 1, 2 y 3 (CENTRAL ve todos).
    /// </param>
    private static async Task<ApiContext> Datos(bool asignarTodo = true)
    {
        var ctx = Memoria();
        ctx.Sedes.AddRange(new Sede { Id = 1, Nombre = "CENTRAL" }, new Sede { Id = 2, Nombre = "PUNO" }, new Sede { Id = 3, Nombre = "JULIACA" });
        ctx.Especialidads.AddRange(new Especialidad { Id = 1, Nombre = "DERMATOLOGIA" }, new Especialidad { Id = 2, Nombre = "MEDICINA INTERNA" });
        ctx.Personas.AddRange(new Persona { Id = 1, NombreCompleto = "ANA PEREZ " }, new Persona { Id = 2, NombreCompleto = "LUIS ROJAS" });
        ctx.Medicos.AddRange(
            new Medico { Id = 10, Cmp = "091379", SedeId = 1, PersonaId = 1, EspecialidadId = 1, CreadorId = 1, ModificadorId = 1 },
            new Medico { Id = 11, Cmp = "91379", SedeId = 2, PersonaId = 1, EspecialidadId = 1, CreadorId = 1, ModificadorId = 1 },
            new Medico { Id = 20, Cmp = "24669", SedeId = 1, PersonaId = 2, EspecialidadId = 2, CreadorId = 1, ModificadorId = 1 },
            new Medico { Id = 30, Cmp = null, SedeId = 1, PersonaId = 2, EspecialidadId = 2, CreadorId = 1, ModificadorId = 1 });
        ctx.ListaPrecios.AddRange(
            new ListaPrecio { Id = 1, Producto = "ABLANDADOR DE COMEDONES SOL CSP 20 ML", Ifas = "RESORCINA, AC.SALICILICO", CodigoA = "A001", PrecioA = 27m, PrecioB = 30m, PrecioC = 54m, Especialidad1 = "DERM", Especialidad2 = "COSM", Enfermedades = "ACNE", Categoria = "FM" },
            new ListaPrecio { Id = 2, Producto = "ACICLOVIR JARABE C.S.P 120 ML", Ifas = "ACICLOVIR 200mg/5ml", CodigoA = "A002", PrecioA = 37m, PrecioB = 43m, PrecioC = 75m, Especialidad1 = "PED", Categoria = "FM" },
            new ListaPrecio { Id = 3, Producto = "SHAMPOO VETERINARIO", CodigoA = "V001", PrecioA = null, Especialidad1 = "DERM", Categoria = "FMVET" },
            new ListaPrecio { Id = 4, Producto = "PRODUCTO RETIRADO", CodigoA = "X", PrecioA = 10m, Activo = false });
        if (asignarTodo)
        {
            foreach (var productoId in new[] { 1, 2, 3, 4 })
                ctx.MedicoProductoAsignados.Add(new MedicoProductoAsignado { ListaPrecioId = productoId, MedicoId = 10, Cmp = "91379" });
            foreach (var productoId in new[] { 1, 2, 3 })
                ctx.MedicoProductoAsignados.Add(new MedicoProductoAsignado { ListaPrecioId = productoId, MedicoId = 11, Cmp = "91379" });
            foreach (var productoId in new[] { 1, 2 })
                ctx.MedicoProductoAsignados.Add(new MedicoProductoAsignado { ListaPrecioId = productoId, MedicoId = 20, Cmp = "24669" });
        }
        foreach (var productoId in new[] { 1, 2, 3 })
            ctx.ListaPreciosDisponible.Add(new ListaPrecioDisponible { ListaPrecioId = productoId, SedeId = 2 });
        await ctx.SaveChangesAsync();
        return ctx;
    }

    private static SesionMedico SesionDe(MedicoLoginRes login)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login.Token);
        return new SesionMedico(int.Parse(jwt.Claims.First(c => c.Type == AppMedicoTokens.ClaimAcceso).Value),
                                int.Parse(jwt.Claims.First(c => c.Type == AppMedicoTokens.ClaimVersion).Value));
    }

    private static async Task<MedicoLoginRes> EntrarComoPerez(AppMedicoService s)
    {
        await s.AsignarAcceso(10, "secreto1", usuarioId: 1);
        return await s.Login(new MedicoLoginReq { Cmp = "091379", Contrasena = "secreto1" });
    }

    // ===================== Reglas =====================

    [Theory]
    [InlineData("091379", "91379")]
    [InlineData(" 24 669 ", "24669")]
    [InlineData("000", "000")]
    [InlineData(null, "")]
    public void NormalizarCmp_QuitaEspaciosYCerosALaIzquierda(string? cmp, string esperado) =>
        Assert.Equal(esperado, AppMedicoReglas.NormalizarCmp(cmp));

    [Theory]
    [InlineData("DERMATOLOGIA", "DERM")]
    [InlineData("DERMOESTÉTICA", "DERM,COSM")]
    [InlineData("NEUMOLOGIA PEDIATRICA", "PED")]
    [InlineData("GINECOLOGIA Y OBSTETRICIA", "GO")]
    [InlineData("GERIATRIA", "GER")]
    [InlineData("MEDICINA INTERNA", "")]
    [InlineData("MED.CIRUJANO", "")]
    [InlineData(null, "")]
    public void EspecialidadesSugeridas_SoloCodigosQueExistenEnLaLista(string? especialidad, string esperado)
    {
        var lista = new[] { "DERM", "COSM", "PED", "GER", "ORL", "GO", "ÁC" };
        Assert.Equal(esperado, string.Join(",", AppMedicoReglas.EspecialidadesSugeridas(especialidad, lista)));
    }

    [Fact]
    public void GenerarTemporal_OchoCaracteresSinLetrasConfusas()
    {
        var t = AppMedicoReglas.GenerarTemporal();
        Assert.Equal(8, t.Length);
        Assert.DoesNotContain(t, c => "0O1lI".Contains(c));
    }

    // ===================== Acceso y login =====================

    [Fact]
    public async Task AsignarAcceso_GuardaHashBCrypt_YDevuelveTemporalUnaVez()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);

        var res = await s.AsignarAcceso(10, null, usuarioId: 7);

        Assert.Equal("91379", res.Cmp);
        Assert.NotNull(res.ContrasenaTemporal);
        var acceso = await ctx.MedicoAccesos.SingleAsync();
        Assert.StartsWith("$2", acceso.ContrasenaHash);
        Assert.DoesNotContain(res.ContrasenaTemporal!, acceso.ContrasenaHash);
        Assert.True(acceso.DebeCambiar);
        Assert.Equal(7, acceso.ModificadorId);

        var login = await s.Login(new MedicoLoginReq { Cmp = "91379", Contrasena = res.ContrasenaTemporal });
        Assert.True(login.Medico.DebeCambiarContrasena);
        Assert.Equal("ANA PEREZ", login.Medico.Nombre);
        Assert.Equal(10, login.Medico.MedicoId);
        Assert.Equal(1, login.Medico.SedeId);
        Assert.Equal(new[] { "DERM" }, login.Medico.EspecialidadesSugeridas);
    }

    [Fact]
    public async Task AsignarAcceso_MedicoSinCmp_NoSePuede()
    {
        using var ctx = await Datos();
        await Assert.ThrowsAsync<BadRequestException>(() => Servicio(ctx).AsignarAcceso(30, "secreto1", 1));
        await Assert.ThrowsAsync<NotFoundException>(() => Servicio(ctx).AsignarAcceso(999, "secreto1", 1));
    }

    [Fact]
    public async Task Login_ContrasenaIncorrecta_YBloqueoTrasCincoIntentos()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        await s.AsignarAcceso(20, "correcta1", 1);

        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Login(new MedicoLoginReq { Cmp = "24669", Contrasena = "mala" }));
        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Login(new MedicoLoginReq { Cmp = "99999", Contrasena = "correcta1" }));
        await Assert.ThrowsAsync<BadRequestException>(() => s.Login(new MedicoLoginReq { Cmp = "", Contrasena = "x" }));

        for (int i = 0; i < 4; i++)
            await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Login(new MedicoLoginReq { Cmp = "24669", Contrasena = "mala" }));

        // Quinto intento fallido acumulado: bloqueado aunque ahora ponga la correcta
        var ex = await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Login(new MedicoLoginReq { Cmp = "24669", Contrasena = "correcta1" }));
        Assert.Contains("intentos", ex.Message);
    }

    [Fact]
    public async Task Login_AccesoDesactivado_NoEntra()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        await s.AsignarAcceso(20, "correcta1", 1);
        await s.CambiarActivoAcceso(20, false, 1);

        var ex = await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Login(new MedicoLoginReq { Cmp = "24669", Contrasena = "correcta1" }));
        Assert.Contains("desactivado", ex.Message);
    }

    [Fact]
    public async Task Token_EsDeMedico_NoSirveComoTokenDelPersonal()
    {
        using var ctx = await Datos();
        var login = await EntrarComoPerez(Servicio(ctx));
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };

        var principal = handler.ValidateToken(login.Token, AppMedicoTokens.Validacion(Secreto), out _);
        Assert.Equal("91379", principal.FindFirst(AppMedicoTokens.ClaimCmp)?.Value);
        Assert.True(AppMedicoTokens.AccesoId(principal) > 0);
        // Los filtros del personal no lo confunden con un usuario
        Assert.Equal(0, JwtTokens.UsuarioId(principal));
        Assert.Equal(0, JwtTokens.Rol(principal));

        var parametrosPersonal = new TokenValidationParameters
        {
            ValidIssuer = JwtTokens.Issuer, ValidAudience = JwtTokens.Audience, IssuerSigningKey = JwtTokens.CrearClave(Secreto),
        };
        Assert.ThrowsAny<SecurityTokenException>(() => handler.ValidateToken(login.Token, parametrosPersonal, out _));
    }

    [Fact]
    public async Task RestablecerContrasena_InvalidaLaSesionAnterior()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        Assert.Equal("91379", (await s.Perfil(sesion)).Cmp);

        await s.AsignarAcceso(11, "otraClave9", 1); // misma doctora, fila de Puno

        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Perfil(sesion));
        Assert.Single(ctx.MedicoAccesos); // un solo acceso por CMP
    }

    [Fact]
    public async Task CambiarContrasena_ValidaActual_YDevuelveTokenNuevo()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        await Assert.ThrowsAsync<BadRequestException>(() => s.CambiarContrasena(sesion, new MedicoCambiarContrasenaReq { Actual = "mala", Nueva = "nueva123" }));
        await Assert.ThrowsAsync<BadRequestException>(() => s.CambiarContrasena(sesion, new MedicoCambiarContrasenaReq { Actual = "secreto1", Nueva = "123" }));

        var res = await s.CambiarContrasena(sesion, new MedicoCambiarContrasenaReq { Actual = "secreto1", Nueva = "nueva123" });
        Assert.False(res.Medico.DebeCambiarContrasena);
        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Perfil(sesion)); // token viejo
        Assert.Equal("91379", (await s.Perfil(SesionDe(res))).Cmp);
        await s.Login(new MedicoLoginReq { Cmp = "091379", Contrasena = "nueva123" });
    }

    // ===================== Catálogo =====================

    [Fact]
    public async Task Catalogo_SoloActivos_PrecioListaA_YFiltros()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        var todo = await s.Catalogo(sesion, null, null, null, false, 1, 50);
        Assert.Equal(3, todo.Total);
        var ablandador = todo.Items.Single(i => i.Id == 1);
        Assert.Equal(27m, ablandador.Precio); // Lista A (MED), no B ni C
        Assert.Equal("A001", ablandador.Codigo);
        Assert.Equal(new[] { "DERM", "COSM" }, ablandador.Especialidades);
        Assert.Null(todo.Items.Single(i => i.Id == 3).Precio);

        Assert.Equal(new[] { 1, 3 }, (await s.Catalogo(sesion, null, "derm", null, false, 1, 50)).Items.Select(i => i.Id));
        Assert.Equal(new[] { 3 }, (await s.Catalogo(sesion, null, "DERM", "fmvet", false, 1, 50)).Items.Select(i => i.Id));
        Assert.Equal(new[] { 2 }, (await s.Catalogo(sesion, "aciclovir", null, null, false, 1, 50)).Items.Select(i => i.Id));
        Assert.Equal(new[] { 1 }, (await s.Catalogo(sesion, "acne", null, null, false, 1, 50)).Items.Select(i => i.Id));

        var pagina2 = await s.Catalogo(sesion, null, null, null, false, 2, 2);
        Assert.Equal(3, pagina2.Total);
        Assert.Single(pagina2.Items);
    }

    [Fact]
    public async Task Favoritos_SeMarcanPorCmp_YFiltran()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        await s.MarcarFavorito(sesion, 2, true);
        await s.MarcarFavorito(sesion, 2, true); // no duplica
        Assert.Single(ctx.MedicoProductoFavoritos);
        await Assert.ThrowsAsync<NotFoundException>(() => s.MarcarFavorito(sesion, 4, true)); // desactivado

        var favs = await s.Catalogo(sesion, null, null, null, true, 1, 50);
        Assert.Equal(new[] { 2 }, favs.Items.Select(i => i.Id));
        Assert.True(favs.Items[0].Favorito);

        await s.MarcarFavorito(sesion, 2, false);
        Assert.Empty((await s.Catalogo(sesion, null, null, null, true, 1, 50)).Items);
    }

    // ===================== Productos asignados (Lista de Precios → Médicos) =====================

    [Fact]
    public async Task Asignacion_DirectorioDeTodasLasSedes_AsignarYQuitar()
    {
        using var ctx = await Datos(asignarTodo: false);
        var pm = new ProductoMedicoService(ctx);

        var directorio = await pm.MedicosAsignables();
        Assert.Equal(new[] { 10, 11, 20, 30 }, directorio.Select(m => m.Id).OrderBy(i => i));
        Assert.Equal("PUNO", directorio.Single(m => m.Id == 11).Sede);
        Assert.Equal("ANA PEREZ", directorio.Single(m => m.Id == 10).Nombre);

        var asignados = await pm.Asignar(1, new[] { 10, 20 }, usuarioId: 5);
        Assert.Equal(new[] { 10, 20 }, asignados.Select(a => a.MedicoId).OrderBy(i => i));
        Assert.Equal("91379", ctx.MedicoProductoAsignados.Single(a => a.MedicoId == 10).Cmp);
        Assert.Equal(5, ctx.MedicoProductoAsignados.Single(a => a.MedicoId == 10).CreadorId);

        // La misma fila no se duplica; la misma médica en OTRA sede sí se asigna (cada sede asigna lo suyo)
        await pm.Asignar(1, new[] { 11, 10 }, usuarioId: 5);
        Assert.Equal(3, ctx.MedicoProductoAsignados.Count());

        // Desde PUNO solo se ven y se asignan los médicos de PUNO
        Assert.Equal(new[] { 11 }, (await pm.MedicosAsignables(2)).Select(m => m.Id));
        Assert.Equal(new[] { 11 }, (await pm.Asignaciones(2)).Select(a => a.MedicoId));
        await Assert.ThrowsAsync<BadRequestException>(() => pm.Asignar(2, new[] { 10 }, 5, sedeId: 2));
        await Assert.ThrowsAsync<BadRequestException>(() => pm.Quitar(1, 10, sedeId: 2));
        // CENTRAL ve las de todas las sedes
        Assert.Equal(3, (await pm.Asignaciones(1)).Count);

        await Assert.ThrowsAsync<NotFoundException>(() => pm.Asignar(1, new[] { 999 }, 5));
        await Assert.ThrowsAsync<NotFoundException>(() => pm.Asignar(4, new[] { 10 }, 5)); // producto desactivado
        await Assert.ThrowsAsync<BadRequestException>(() => pm.Asignar(1, Array.Empty<int>(), 5));

        await pm.Asignar(2, new[] { 30 }, 5); // médico sin CMP
        Assert.Equal(4, (await pm.Asignaciones()).Count);

        var quedan = await pm.Quitar(1, 20);
        Assert.Equal(new[] { 10, 11 }, quedan.Select(a => a.MedicoId).OrderBy(i => i));
        await Assert.ThrowsAsync<NotFoundException>(() => pm.Quitar(1, 20));
    }

    [Fact]
    public async Task Asignacion_LaAppSoloMuestraYDejaPedirLosProductosAsignados()
    {
        using var ctx = await Datos(asignarTodo: false);
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        var pm = new ProductoMedicoService(ctx);

        // Sin asignaciones no ve nada
        Assert.Equal(0, (await s.Catalogo(sesion, null, null, null, false, 1, 50)).Total);
        Assert.Empty(await s.EspecialidadesCatalogo(sesion));

        // Asignado a su fila de Puno (#11): lo ve en PUNO, no en CENTRAL (cada sede asigna lo suyo)
        await pm.Asignar(2, new[] { 11 }, 1);
        await pm.Asignar(3, new[] { 20 }, 1); // de otro médico

        // Con o sin soloAsignados, el catálogo es solo lo asignado en la sede
        var puno = await s.Catalogo(sesion, null, null, null, false, 1, 50, sedeId: 2);
        Assert.Equal(new[] { 2 }, puno.Items.Select(i => i.Id));
        Assert.True(puno.Items[0].Asignado);
        Assert.Equal(new[] { 2 }, (await s.Catalogo(sesion, null, null, null, false, 1, 50, soloAsignados: true, sedeId: 2)).Items.Select(i => i.Id));
        Assert.Equal(0, (await s.Catalogo(sesion, null, null, null, false, 1, 50)).Total); // sede principal: CENTRAL
        Assert.Equal(new[] { "PED" }, await s.EspecialidadesCatalogo(sesion));

        // No puede marcar de favorito ni pedir lo que no le asignaron, ni pedir en CENTRAL lo asignado en PUNO
        await Assert.ThrowsAsync<NotFoundException>(() => s.MarcarFavorito(sesion, 1, true));
        await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion, new PedidoMedicoCreateReq
            { SedeId = 2, Items = { new() { ProductoId = 3, Cantidad = 1 } } }));
        await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion, new PedidoMedicoCreateReq
            { SedeId = 1, Items = { new() { ProductoId = 2, Cantidad = 1 } } }));
        var pedido = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 2, Items = { new() { ProductoId = 2, Cantidad = 1 } } });
        Assert.Equal(37m, pedido.Total);

        // Asignar a un médico de PUNO agrega el producto a la lista de PUNO; si después PUNO lo quita de su lista,
        // el médico deja de verlo
        ctx.ListaPreciosDisponible.RemoveRange(ctx.ListaPreciosDisponible.Where(d => d.ListaPrecioId == 1));
        await ctx.SaveChangesAsync();
        await pm.Asignar(1, new[] { 11 }, 1);
        Assert.True(ctx.ListaPreciosDisponible.Any(d => d.ListaPrecioId == 1 && d.SedeId == 2));
        Assert.Equal(new[] { 1, 2 }, (await s.Catalogo(sesion, null, null, null, false, 1, 50, sedeId: 2)).Items.Select(i => i.Id).OrderBy(i => i));
        ctx.ListaPreciosDisponible.RemoveRange(ctx.ListaPreciosDisponible.Where(d => d.ListaPrecioId == 1));
        await ctx.SaveChangesAsync();
        Assert.Equal(new[] { 2 }, (await s.Catalogo(sesion, null, null, null, false, 1, 50, sedeId: 2)).Items.Select(i => i.Id));
    }

    // ===================== Pedidos =====================

    [Fact]
    public async Task CrearPedido_PreciosDelServidor_MedicoDeLaSedeElegida()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        var pedido = await s.CrearPedido(sesion, new PedidoMedicoCreateReq
        {
            SedeId = 2,
            PacienteNombre = "  JUAN QUISPE ",
            PacienteDni = "12345678",
            Observacion = "Urgente",
            Items =
            {
                new PedidoMedicoItemReq { ProductoId = 1, Cantidad = 2, Observacion = "aplicar de noche" },
                new PedidoMedicoItemReq { ProductoId = 3, Cantidad = 1 },
            },
        });

        Assert.Equal(EstadosPedidoMedico.Pendiente, pedido.Estado);
        Assert.Equal(11, pedido.MedicoId); // fila de la doctora en Puno
        Assert.Equal("PUNO", pedido.Sede);
        Assert.Equal("JUAN QUISPE", pedido.PacienteNombre);
        Assert.Equal(54m, pedido.Total); // 2 × 27 + 1 × (sin precio = 0)
        Assert.Equal(2, pedido.CantidadItems);
        var d1 = pedido.Detalles.Single(d => d.ProductoId == 1);
        Assert.Equal(27m, d1.PrecioUnitario);
        Assert.Equal("ABLANDADOR DE COMEDONES SOL CSP 20 ML", d1.Producto);
        Assert.Equal("aplicar de noche", d1.Observacion);
        Assert.Equal("ANA PEREZ", pedido.Medico);

        // En una sede donde no está registrada no tiene productos asignados: no puede pedir ahí
        await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion,
            new PedidoMedicoCreateReq { SedeId = 3, Items = { new() { ProductoId = 2, Cantidad = 1 } } }));
        // Sin sede: la de su primera fila (Central)
        var sinSede = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { Items = { new() { ProductoId = 2, Cantidad = 1 } } });
        Assert.Equal(1, sinSede.SedeId);
    }

    [Theory]
    [InlineData(0, 1, null, null)]       // cantidad 0
    [InlineData(1000, 1, null, null)]    // cantidad excesiva
    [InlineData(1, 4, null, null)]       // producto desactivado
    [InlineData(1, 999, null, null)]     // producto inexistente
    [InlineData(1, 1, "1234", null)]     // documento corto
    [InlineData(1, 1, null, 99)]         // sede inexistente
    public async Task CrearPedido_DatosInvalidos_NoSeGuarda(int cantidad, int productoId, string? dni, int? sedeId)
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion, new PedidoMedicoCreateReq
        {
            SedeId = sedeId, PacienteDni = dni, Items = { new() { ProductoId = productoId, Cantidad = cantidad } },
        }));
        await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion, new PedidoMedicoCreateReq()));
        Assert.Empty(ctx.PedidosMedico);
    }

    [Fact]
    public async Task MisPedidos_SoloLosPropios_YAnularSoloPendiente()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var perez = SesionDe(await EntrarComoPerez(s));
        await s.AsignarAcceso(20, "rojas123", 1);
        var rojas = SesionDe(await s.Login(new MedicoLoginReq { Cmp = "24669", Contrasena = "rojas123" }));

        var p1 = await s.CrearPedido(perez, new PedidoMedicoCreateReq { Items = { new() { ProductoId = 1, Cantidad = 1 } } });
        var p2 = await s.CrearPedido(perez, new PedidoMedicoCreateReq { Items = { new() { ProductoId = 2, Cantidad = 3 } } });
        await s.CrearPedido(rojas, new PedidoMedicoCreateReq { Items = { new() { ProductoId = 2, Cantidad = 1 } } });

        var mios = await s.MisPedidos(perez);
        Assert.Equal(new[] { p2.Id, p1.Id }, mios.Select(p => p.Id)); // más reciente primero
        Assert.Equal(3, mios[0].Detalles.Single().Cantidad);
        await Assert.ThrowsAsync<NotFoundException>(() => s.MiPedido(rojas, p1.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => s.AnularMiPedido(rojas, p1.Id));

        // El personal lo recibe: el médico ya no puede anularlo
        await s.CambiarEstado(p1.Id, new PedidoMedicoEstadoReq { Estado = "recibido" }, usuarioId: 5);
        await Assert.ThrowsAsync<BadRequestException>(() => s.AnularMiPedido(perez, p1.Id));

        var anulado = await s.AnularMiPedido(perez, p2.Id);
        Assert.Equal(EstadosPedidoMedico.Anulado, anulado.Estado);
    }

    [Fact]
    public async Task CambiarEstado_Personal_ReglasYMensajeParaElMedico()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var perez = SesionDe(await EntrarComoPerez(s));
        var p = await s.CrearPedido(perez, new PedidoMedicoCreateReq { SedeId = 1, Items = { new() { ProductoId = 1, Cantidad = 1 } } });

        Assert.Equal(1, await s.ContarPendientes(1));
        Assert.Equal(0, await s.ContarPendientes(2));

        await Assert.ThrowsAsync<BadRequestException>(() => s.CambiarEstado(p.Id, new PedidoMedicoEstadoReq { Estado = "VOLANDO" }, 5));
        await Assert.ThrowsAsync<BadRequestException>(() => s.CambiarEstado(p.Id, new PedidoMedicoEstadoReq { Estado = "ANULADO" }, 5)); // sin motivo
        await Assert.ThrowsAsync<NotFoundException>(() => s.CambiarEstado(999, new PedidoMedicoEstadoReq { Estado = "LISTO" }, 5));

        var listo = await s.CambiarEstado(p.Id, new PedidoMedicoEstadoReq { Estado = "listo", Respuesta = "Puede recogerlo desde las 4 pm" }, 5);
        Assert.Equal(EstadosPedidoMedico.Listo, listo.Estado);
        Assert.Equal("Puede recogerlo desde las 4 pm", (await s.MiPedido(perez, p.Id)).Respuesta);

        await s.CambiarEstado(p.Id, new PedidoMedicoEstadoReq { Estado = "ENTREGADO" }, 5);
        await Assert.ThrowsAsync<BadRequestException>(() => s.CambiarEstado(p.Id, new PedidoMedicoEstadoReq { Estado = "EN PROCESO" }, 5));

        var lista = await s.ListarPedidos(1, "entregado", 30);
        Assert.Equal(p.Id, Assert.Single(lista).Id);
        Assert.Empty(await s.ListarPedidos(2, null, null));
        Assert.Equal(5, (await ctx.PedidosMedico.SingleAsync()).ModificadorId);
    }

    // ===================== Traducción a PostgreSQL =====================

    internal sealed class SinBase : Microsoft.EntityFrameworkCore.Diagnostics.DbConnectionInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult> ConnectionOpeningAsync(
            System.Data.Common.DbConnection c, Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData d,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult r, CancellationToken t = default)
            => ValueTask.FromResult(Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult.Suppress());
        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult ConnectionOpening(
            System.Data.Common.DbConnection c, Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData d,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult r)
            => Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult.Suppress();
    }

    internal sealed class SinFilas : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public List<string> Sql { get; } = new();
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand cmd, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData d,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> r, CancellationToken t = default)
        {
            Sql.Add(cmd.CommandText);
            return ValueTask.FromResult(Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>
                .SuppressWithResult(new System.Data.DataTable().CreateDataReader()));
        }
    }

    [Fact]
    public async Task Consultas_SeTraducenASqlDePostgres()
    {
        var filas = new SinFilas();
        using var ctx = new ApiContext(new DbContextOptionsBuilder<ApiContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x")
            .AddInterceptors(new SinBase(), filas).Options);

        // Sin ejecutar: el SQL que arma EF para el catálogo y la búsqueda por CMP
        var catalogo = AppMedicoConsultas.Catalogo(ctx, "acne", "DERM", "FM", new[] { 1, 2 }).ToQueryString();
        Assert.Contains("lista_precios_av", catalogo);
        Assert.Contains("especialidad1", catalogo);
        var cmp = AppMedicoConsultas.FilasDelCmp(ctx, "91379").ToQueryString();
        Assert.Contains("medicos", cmp);
        Assert.Contains("nombreCompleto", cmp);
        Assert.Contains("personas", AppMedicoConsultas.PersonasDeMedicos(ctx, new[] { 10, 11 }).ToQueryString());

        var pacientes = AppMedicoConsultas.Pacientes(ctx, 1, "40112233", new[] { "PENA", "JOSE" }, id: 5).Take(15).ToQueryString();
        Assert.Contains("pacientes", pacientes);
        Assert.Contains("sede_id", pacientes);

        // Ejecutadas contra un PostgreSQL simulado (0 filas)
        var s = Servicio(ctx);
        Assert.Empty(await s.ListarPedidos(1, "PENDIENTE", 30));
        var pm = new ProductoMedicoService(ctx);
        Assert.Empty(await pm.Asignaciones());
        Assert.Empty(await pm.MedicosAsignables());
        Assert.Empty(await s.Accesos());
        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Login(new MedicoLoginReq { Cmp = "91379", Contrasena = "x" }));
        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.Perfil(new SesionMedico(1, 1)));

        Assert.Contains(filas.Sql, q => q.Contains("pedidos_medico") && q.Contains("sedes"));
        Assert.Contains(filas.Sql, q => q.Contains("medico_acceso"));
    }

    [Fact]
    public void SqlDeArranque_SinFkHaciaTablasAntiguas_YSeparadoPorSentencias()
    {
        var sentencias = DatabaseStartupMigrator.SentenciasSql(DatabaseStartupMigrator.LeerSqlEmbebido("app_medico.sql"));

        foreach (var tabla in new[] { "medico_acceso", "medico_producto_favorito", "pedidos_medico", "pedidos_medico_detalle" })
            Assert.Contains(sentencias, s => s.StartsWith($"CREATE TABLE IF NOT EXISTS {tabla} ("));
        // Un FK a medicos/sedes/pedidos/usuarios/lista_precios_av hacía fallar la creación en producción
        foreach (var antigua in new[] { "medicos(", "sedes(", "pedidos(", "usuarios(", "lista_precios_av(" })
            Assert.DoesNotContain(sentencias, s => s.Contains($"REFERENCES {antigua}"));
        Assert.All(sentencias, s => Assert.DoesNotContain("--", s));
    }

    // ===================== Perfil y foto del médico =====================

    private sealed class AlmacenFalso : IAlmacenamientoArchivos
    {
        public bool EstaConfigurado { get; set; } = true;
        public bool FallaAlBorrar { get; set; }
        public Dictionary<string, string> Archivos { get; } = new(); // clave → tipo

        public Task<ArchivoSubido> SubirAsync(Stream contenido, string key, string contentType, CancellationToken ct = default)
        {
            Archivos[key] = contentType;
            return Task.FromResult(new ArchivoSubido($"https://fotos.test/{key}", key));
        }

        public Task EliminarAsync(string key, CancellationToken ct = default)
        {
            if (FallaAlBorrar) throw new InvalidOperationException("sin permiso");
            Archivos.Remove(key);
            return Task.CompletedTask;
        }
    }

    private static readonly byte[] Jpg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 74, 70, 73, 70, 0, 1, 1 };
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 };

    [Fact]
    public async Task EditarPerfil_GuardaPorCmp_YElTelefonoEnElDirectorioDeTodasSusSedes()
    {
        using var ctx = await Datos();
        // En Puno la misma doctora está registrada con otra persona
        ctx.Personas.Add(new Persona { Id = 3, NombreCompleto = "ANA PEREZ", Telefono = "051-1" });
        (await ctx.Medicos.FindAsync(11))!.PersonaId = 3;
        await ctx.SaveChangesAsync();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        var antes = await s.Perfil(sesion);
        Assert.True(antes.PerfilEditable);
        Assert.Equal("051-1", antes.Telefono);

        var p = await s.EditarPerfil(sesion, new MedicoPerfilEditarReq
        {
            Telefono = " 987 654 321 ", Correo = " Ana.Perez@Clinica.PE ", Consultorio = " Clínica Central ", Presentacion = "   ",
        });

        Assert.Equal("987 654 321", p.Telefono);
        Assert.Equal("ana.perez@clinica.pe", p.Correo);
        Assert.Equal("Clínica Central", p.Consultorio);
        Assert.Null(p.Presentacion);
        // Los datos oficiales no cambian
        Assert.Equal("ANA PEREZ", p.Nombre);
        Assert.Equal("DERMATOLOGIA", p.Especialidad);
        Assert.Equal("987 654 321", (await ctx.Personas.FindAsync(1))!.Telefono);
        Assert.Equal("987 654 321", (await ctx.Personas.FindAsync(3))!.Telefono);
        Assert.Null((await ctx.Personas.FindAsync(2))!.Telefono); // el otro médico no se toca
    }

    [Theory]
    [InlineData("12345", null, "teléfono")]
    [InlineData("llámame", null, "teléfono")]
    [InlineData(null, null, "teléfono")] // ya tenía uno: no se borra
    [InlineData("999888777", "ana@clinica", "correo")]
    [InlineData("999888777", "ana clinica@x.pe", "correo")]
    public async Task EditarPerfil_DatosInvalidos_NoGuardaNada(string? telefono, string? correo, string mensaje)
    {
        using var ctx = await Datos();
        (await ctx.Personas.FindAsync(1))!.Telefono = "999888777";
        await ctx.SaveChangesAsync();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        var ex = await Assert.ThrowsAsync<BadRequestException>(() =>
            s.EditarPerfil(sesion, new MedicoPerfilEditarReq { Telefono = telefono, Correo = correo, Consultorio = "X" }));

        Assert.Contains(mensaje, ex.Message);
        var p = await s.Perfil(sesion);
        Assert.Equal("999888777", p.Telefono);
        Assert.Null(p.Consultorio);
    }

    [Fact]
    public async Task EditarPerfil_TelefonoAntiguoSinCambios_YTextosLargos()
    {
        using var ctx = await Datos();
        (await ctx.Personas.FindAsync(1))!.Telefono = "987654321 / 054-221 anexo";
        await ctx.SaveChangesAsync();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        MedicoPerfilEditarReq Req(int largo) => new() { Telefono = "987654321 / 054-221 anexo", Presentacion = new string('a', largo) };

        Assert.Equal(280, (await s.EditarPerfil(sesion, Req(280))).Presentacion!.Length);
        await Assert.ThrowsAsync<BadRequestException>(() => s.EditarPerfil(sesion, Req(281)));
    }

    [Fact]
    public async Task Foto_SubirCambiarYQuitar_BorraLaAnterior_YSoloAfectaAlMedicoDelToken()
    {
        using var ctx = await Datos();
        var almacen = new AlmacenFalso();
        var s = new AppMedicoService(ctx, Options.Create(new JwtOptions { Secret = Secreto }), almacen);
        var sesion = SesionDe(await EntrarComoPerez(s));
        await s.AsignarAcceso(20, "correcta1", 1);
        var otro = SesionDe(await s.Login(new MedicoLoginReq { Cmp = "24669", Contrasena = "correcta1" }));

        var p1 = await s.SubirFoto(sesion, Jpg);
        var (clave1, tipo1) = Assert.Single(almacen.Archivos);
        Assert.Equal($"https://fotos.test/{clave1}", p1.FotoUrl);
        Assert.Equal("image/jpeg", tipo1);
        Assert.Matches("^medicos/[0-9a-f]{32}\\.jpg$", clave1); // al azar, sin el CMP
        Assert.Null((await s.Perfil(otro)).FotoUrl);

        var p2 = await s.SubirFoto(sesion, Png);
        Assert.NotEqual(p1.FotoUrl, p2.FotoUrl);
        Assert.EndsWith(".png", Assert.Single(almacen.Archivos).Key);

        // Aunque S3 no deje borrar, el perfil queda sin foto
        almacen.FallaAlBorrar = true;
        Assert.Null((await s.QuitarFoto(sesion)).FotoUrl);
        Assert.Null((await s.QuitarFoto(sesion)).FotoUrl);
    }

    [Fact]
    public async Task Foto_SeValidaPorContenidoYTamano()
    {
        using var ctx = await Datos();
        var almacen = new AlmacenFalso();
        var s = new AppMedicoService(ctx, Options.Create(new JwtOptions { Secret = Secreto }), almacen);
        var sesion = SesionDe(await EntrarComoPerez(s));

        var grande = new byte[AppMedicoReglas.MaxBytesFoto + 1];
        Jpg.CopyTo(grande, 0);
        await Assert.ThrowsAsync<BadRequestException>(() => s.SubirFoto(sesion, grande));
        await Assert.ThrowsAsync<BadRequestException>(() => s.SubirFoto(sesion, Array.Empty<byte>()));
        await Assert.ThrowsAsync<BadRequestException>(() => s.SubirFoto(sesion, "<svg onload=alert(1)></svg>"u8.ToArray()));
        await Assert.ThrowsAsync<NoAutorizadoException>(() => s.SubirFoto(new SesionMedico(sesion.AccesoId, 99), Jpg));
        Assert.Empty(almacen.Archivos);

        almacen.EstaConfigurado = false;
        await Assert.ThrowsAsync<ServerException>(() => s.SubirFoto(sesion, Jpg));
        Assert.Null((await s.Perfil(sesion)).FotoUrl);
    }

    [Fact]
    public void LeerBase64_ConYSinPrefijo_YTextoInvalido()
    {
        var b64 = Convert.ToBase64String(Jpg);
        Assert.Equal(Jpg, AppMedicoReglas.LeerBase64(b64));
        Assert.Equal(Jpg, AppMedicoReglas.LeerBase64($"data:image/jpeg;base64,{b64}"));
        Assert.Null(AppMedicoReglas.LeerBase64("no es base64"));
        Assert.Null(AppMedicoReglas.LeerBase64(null));
    }

    [Fact]
    public void SqlDeArranque_AgregaLasColumnasDelPerfil_Idempotente()
    {
        var sentencias = DatabaseStartupMigrator.SentenciasSql(DatabaseStartupMigrator.LeerSqlEmbebido("app_medico.sql"));
        foreach (var columna in new[] { "foto_url", "foto_key", "correo", "consultorio", "presentacion" })
            Assert.Contains(sentencias, s => s.StartsWith($"ALTER TABLE medico_acceso ADD COLUMN IF NOT EXISTS {columna} "));
    }

    // ===================== Pacientes: búsqueda y DNI =====================

    private sealed class ReniecFalso : IConsultaDocumentos
    {
        public bool EstaConfigurado { get; set; } = true;
        public int Consultas { get; private set; }
        public RespuestaDocumento Respuesta { get; set; } = new(System.Net.HttpStatusCode.OK,
            "{\"estado\":true,\"mensaje\":\"Encontrado\",\"resultado\":{\"nombres\":\"MARIA LUZ\",\"apellido_paterno\":\"SOTO\",\"apellido_materno\":\"RIOS\",\"direccion\":\"AV X\"}}");

        public Task<RespuestaDocumento> ConsultarDniAsync(string dni, CancellationToken ct = default)
        {
            Consultas++;
            return Task.FromResult(Respuesta);
        }

        public Task<RespuestaDocumento> ConsultarRucAsync(string ruc, CancellationToken ct = default) => throw new NotSupportedException();
    }

    /// <summary>José Peña en Central (1) y Puno (2); Rosa Díaz solo en Juliaca (3), donde la Dra. Pérez no está.</summary>
    private static async Task<(ApiContext Ctx, AppMedicoService S, ReniecFalso Reniec, SesionMedico Sesion)> DatosPacientes(int limite = 100)
    {
        var ctx = await Datos();
        ctx.Personas.AddRange(
            new Persona { Id = 50, NombreCompleto = " José Peña Díaz ", Dni = "40112233", Telefono = "999111222" },
            new Persona { Id = 51, NombreCompleto = "ROSA DIAZ", Dni = "40445566" });
        ctx.Pacientes.AddRange(
            new Paciente { Id = 500, PersonaId = 50, SedeId = 1, CreadorId = 1, ModificadorId = 1 },
            new Paciente { Id = 501, PersonaId = 50, SedeId = 2, CreadorId = 1, ModificadorId = 1 },
            new Paciente { Id = 502, PersonaId = 51, SedeId = 3, CreadorId = 1, ModificadorId = 1 });
        await ctx.SaveChangesAsync();
        var reniec = new ReniecFalso();
        var s = new AppMedicoService(ctx, Options.Create(new JwtOptions { Secret = Secreto }),
            documentos: reniec, limite: new LimiteConsultasPorMinuto(limite));
        return (ctx, s, reniec, SesionDe(await EntrarComoPerez(s)));
    }

    [Theory]
    [InlineData("pena jose")] // sin tildes ni orden
    [InlineData("PEÑ")]
    [InlineData("40112233")]
    public async Task BuscarPacientes_SoloLosDeLaSede_ConDocumentoOculto(string texto)
    {
        var (ctx, s, _, sesion) = await DatosPacientes();
        using (ctx)
        {
            var p = Assert.Single(await s.BuscarPacientes(sesion, new PacienteBuscarReq { SedeId = 1, Texto = texto }));
            Assert.Equal(500, p.Id);
            Assert.Equal("José Peña Díaz", p.Nombre);
            Assert.Equal("•••••233", p.Documento);
        }
    }

    [Theory]
    [InlineData(3, "rosa")] // sede donde no está registrada
    [InlineData(0, "rosa")]
    [InlineData(1, "jo")]
    [InlineData(1, " ")]
    [InlineData(1, "4011")] // documento incompleto: no se puede tantear
    public async Task BuscarPacientes_SedeAjenaOTextoCorto_NoBusca(int sedeId, string texto)
    {
        var (ctx, s, _, sesion) = await DatosPacientes();
        using (ctx)
            await Assert.ThrowsAsync<BadRequestException>(() => s.BuscarPacientes(sesion, new PacienteBuscarReq { SedeId = sedeId, Texto = texto }));
    }

    [Fact]
    public async Task BuscarPacientes_TieneLimitePorMinuto()
    {
        var (ctx, s, _, sesion) = await DatosPacientes(limite: 2);
        using (ctx)
        {
            var req = new PacienteBuscarReq { SedeId = 1, Texto = "jose" };
            await s.BuscarPacientes(sesion, req);
            await s.BuscarPacientes(sesion, req);
            var ex = await Assert.ThrowsAsync<BadRequestException>(() => s.BuscarPacientes(sesion, req));
            Assert.Contains("Demasiadas", ex.Message);
        }
    }

    [Fact]
    public async Task ConsultarDni_PrimeroLaSede_LuegoReniec()
    {
        var (ctx, s, reniec, sesion) = await DatosPacientes();
        using (ctx)
        {
            var conocido = await s.ConsultarDni(sesion, new PacienteDniReq { SedeId = 1, Dni = "40112233" });
            Assert.Equal(500, conocido.Paciente!.Id);
            Assert.Equal(0, reniec.Consultas);

            var nuevo = await s.ConsultarDni(sesion, new PacienteDniReq { SedeId = 1, Dni = " 70123456 " });
            Assert.Equal("MARIA LUZ SOTO RIOS", nuevo.Nombre);
            Assert.Null(nuevo.Paciente);

            // Es paciente de otra sede: no se revela, se consulta RENIEC
            Assert.Null((await s.ConsultarDni(sesion, new PacienteDniReq { SedeId = 3, Dni = "40445566" })).Paciente);
            Assert.Equal(2, reniec.Consultas);

            await Assert.ThrowsAsync<BadRequestException>(() => s.ConsultarDni(sesion, new PacienteDniReq { SedeId = 1, Dni = "1234567A" }));
        }
    }

    [Fact]
    public async Task ConsultarDni_NoEncontradoOReniecCaido()
    {
        var (ctx, s, reniec, sesion) = await DatosPacientes();
        using (ctx)
        {
            var req = new PacienteDniReq { SedeId = 1, Dni = "70123456" };
            reniec.Respuesta = new(System.Net.HttpStatusCode.OK, "{\"estado\":false,\"mensaje\":\"No encontrado\"}");
            await Assert.ThrowsAsync<NotFoundException>(() => s.ConsultarDni(sesion, req));
            // Clave vencida del servidor: no debe verse como sesión inválida del médico
            reniec.Respuesta = new(System.Net.HttpStatusCode.Unauthorized, "");
            await Assert.ThrowsAsync<ServerException>(() => s.ConsultarDni(sesion, req));
            reniec.EstaConfigurado = false;
            await Assert.ThrowsAsync<ServerException>(() => s.ConsultarDni(sesion, req));
        }
    }

    [Fact]
    public async Task CrearPedido_ConPacienteRegistrado_TomaSusDatosDeLaBase()
    {
        var (ctx, s, _, sesion) = await DatosPacientes();
        using (ctx)
        {
            PedidoMedicoCreateReq Req(int sedeId, int pacienteId) => new()
            {
                SedeId = sedeId, PacienteId = pacienteId, PacienteNombre = "OTRO", PacienteDni = "99999999",
                Items = { new() { ProductoId = 1, Cantidad = 1 } },
            };
            var pedido = await s.CrearPedido(sesion, Req(1, 500));
            Assert.Equal("José Peña Díaz", pedido.PacienteNombre);
            Assert.Equal("40112233", pedido.PacienteDni);

            await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion, Req(1, 501))); // es de Puno
            await Assert.ThrowsAsync<BadRequestException>(() => s.CrearPedido(sesion, Req(3, 502))); // sede ajena
        }
    }

    // ===================== Convertir en pedido de Gestión de Pedidos =====================

    [Theory]
    [InlineData("PENDIENTE", EstadosPedidoMedico.Recibido)]
    [InlineData("EN PROCESO", EstadosPedidoMedico.EnProceso)]
    [InlineData("TERMINADO", EstadosPedidoMedico.Listo)]
    [InlineData("PT", EstadosPedidoMedico.Listo)]
    [InlineData("ENTREGADO", EstadosPedidoMedico.Entregado)]
    [InlineData("SEGUIMIENTO", EstadosPedidoMedico.Entregado)]
    [InlineData("DEVUELTO", EstadosPedidoMedico.Anulado)]
    [InlineData("RARO", EstadosPedidoMedico.Recibido)]
    public void DesdePedido_TraduceElEstadoDelPedidoReal(string real, string esperado) =>
        Assert.Equal(esperado, EstadosPedidoMedico.DesdePedido(real, EstadosPedidoMedico.Recibido));

    [Fact]
    public async Task Convertir_ElPacienteEsElMedico_SeRegistraUnaVez_YElEstadoSaleDelPedido()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        var pm = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 1, Items = { new() { ProductoId = 1, Cantidad = 1 } } });

        // La doctora todavía no es paciente de Central: se registra con su misma persona
        var p1 = await s.PacienteDelMedico(pm.Id, sedeId: 1, usuarioId: 7);
        Assert.True(p1.Creado);
        Assert.Equal("ANA PEREZ", p1.Nombre);
        var paciente = await ctx.Pacientes.SingleAsync();
        Assert.Equal(1, paciente.PersonaId);
        Assert.Equal(1, paciente.SedeId);
        Assert.Equal(7, paciente.CreadorId);

        // La segunda vez se reutiliza
        var p2 = await s.PacienteDelMedico(pm.Id, sedeId: 1, usuarioId: 7);
        Assert.False(p2.Creado);
        Assert.Equal(p1.PacienteId, p2.PacienteId);
        Assert.Equal(1, await ctx.Pacientes.CountAsync());

        // Se crea el pedido real y se enlaza: el médico ve el estado del laboratorio
        ctx.Pedidos.Add(new Pedido { Id = 500, Estado = "PENDIENTE", SedeId = 1, MedicoId = 10, PacienteId = p1.PacienteId, CreadorId = 7, ModificadorId = 7 });
        await ctx.SaveChangesAsync();
        var enlazado = await s.CambiarEstado(pm.Id, new PedidoMedicoEstadoReq { Estado = EstadosPedidoMedico.Recibido, PedidoId = 500 }, 7);
        Assert.Equal(500, enlazado.PedidoId);
        Assert.Equal(EstadosPedidoMedico.Recibido, enlazado.Estado);

        var real = await ctx.Pedidos.SingleAsync(x => x.Id == 500);
        real.Estado = "TERMINADO";
        await ctx.SaveChangesAsync();
        var visto = await s.MiPedido(sesion, pm.Id);
        Assert.Equal(EstadosPedidoMedico.Listo, visto.Estado);
        Assert.Equal("TERMINADO", visto.PedidoEstado);

        // Ya enlazado: no se convierte otra vez ni se cambia el estado a mano
        await Assert.ThrowsAsync<BadRequestException>(() => s.PacienteDelMedico(pm.Id, 1, 7));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            s.CambiarEstado(pm.Id, new PedidoMedicoEstadoReq { Estado = EstadosPedidoMedico.EnProceso }, 7));

        // Otro pedido de médico no puede enlazarse al mismo pedido real
        var otro = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 1, Items = { new() { ProductoId = 2, Cantidad = 1 } } });
        await Assert.ThrowsAsync<BadRequestException>(() =>
            s.CambiarEstado(otro.Id, new PedidoMedicoEstadoReq { Estado = EstadosPedidoMedico.Recibido, PedidoId = 500 }, 7));
    }

    [Theory]
    [InlineData("952202143", "51952202143")]
    [InlineData("+51 952-202-143", "51952202143")]
    [InlineData("0051952202143", "51952202143")]
    [InlineData("000-000-000", null)]
    [InlineData("string", null)]
    [InlineData("98765545", null)]
    [InlineData("051-365412", null)]
    [InlineData(null, null)]
    public void Whatsapp_SoloCelularesValidos(string? telefono, string? esperado) =>
        Assert.Equal(esperado, WhatsappUtil.Normalizar(telefono));

    [Fact]
    public async Task CrearPedido_DevuelveElWhatsappDeLaSedeElegida()
    {
        using var ctx = await Datos();
        (await ctx.Sedes.SingleAsync(x => x.Id == 1)).Telefono = "952 202 143";
        (await ctx.Sedes.SingleAsync(x => x.Id == 2)).Telefono = "000-000-000";
        await ctx.SaveChangesAsync();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        var central = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 1, Items = { new() { ProductoId = 1, Cantidad = 1 } } });
        Assert.Equal("51952202143", central.SedeWhatsapp);
        var puno = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 2, Items = { new() { ProductoId = 1, Cantidad = 1 } } });
        Assert.Null(puno.SedeWhatsapp);
    }

    [Fact]
    public async Task Convertido_ElMismoNumeroEnDosSedes_NoFallaYUsaElPedidoDelMedico()
    {
        using var ctx = await Datos();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        var pm = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 1, Items = { new() { ProductoId = 1, Cantidad = 1 } } });

        // pedidos tiene clave (id, sede_id): el N° 500 existe en dos sedes
        ctx.Pedidos.Add(new Pedido { Id = 500, Estado = "ENTREGADO", SedeId = 2, MedicoId = 99, PacienteId = 1, CreadorId = 7, ModificadorId = 7 });
        ctx.Pedidos.Add(new Pedido { Id = 500, Estado = "EN PROCESO", SedeId = 1, MedicoId = pm.MedicoId, PacienteId = 1, CreadorId = 7, ModificadorId = 7 });
        await ctx.SaveChangesAsync();

        var enlazado = await s.CambiarEstado(pm.Id, new PedidoMedicoEstadoReq { Estado = EstadosPedidoMedico.Recibido, PedidoId = 500 }, 7);
        Assert.Equal("EN PROCESO", enlazado.PedidoEstado);

        var fila = Assert.Single(await s.ListarPedidos(1, null, 30));
        Assert.Equal(500, fila.PedidoId);
        Assert.Equal(EstadosPedidoMedico.EnProceso, fila.Estado);
    }

    [Fact]
    public async Task Convertir_ReutilizaAlPacienteConElMismoDni()
    {
        using var ctx = await Datos();
        var persona = await ctx.Personas.SingleAsync(p => p.Id == 1);
        persona.Dni = "40112233";
        ctx.Personas.Add(new Persona { Id = 9, NombreCompleto = "ANA PEREZ (PACIENTE)", Dni = "40112233" });
        ctx.Pacientes.Add(new Paciente { Id = 70, PersonaId = 9, SedeId = 1, CreadorId = 1, ModificadorId = 1 });
        await ctx.SaveChangesAsync();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));
        var pm = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 1, Items = { new() { ProductoId = 1, Cantidad = 1 } } });

        var p = await s.PacienteDelMedico(pm.Id, sedeId: 1, usuarioId: 7);
        Assert.False(p.Creado);
        Assert.Equal(70, p.PacienteId);
    }

    [Fact]
    public async Task PrecioPorSede_CatalogoYPedidoUsanElPrecioDeLaSede()
    {
        var ctx = await Datos();
        // Puno (2) tiene precio propio para el producto 1; Central (1) usa el general (27)
        ctx.ListaPreciosSede.Add(new ListaPrecioSede { ListaPrecioId = 1, SedeId = 2, PrecioA = 31m, PrecioB = 33m, PrecioC = 60m });
        await ctx.SaveChangesAsync();
        var s = Servicio(ctx);
        var sesion = SesionDe(await EntrarComoPerez(s));

        Assert.Equal(27m, (await s.Catalogo(sesion, null, null, null, false, 1, 50)).Items.Single(i => i.Id == 1).Precio); // sede principal: Central
        Assert.Equal(31m, (await s.Catalogo(sesion, null, null, null, false, 1, 50, sedeId: 2)).Items.Single(i => i.Id == 1).Precio);

        var pedido = await s.CrearPedido(sesion, new PedidoMedicoCreateReq { SedeId = 2, Items = new() { new PedidoMedicoItemReq { ProductoId = 1, Cantidad = 2 } } });
        Assert.Equal(62m, pedido.Total);
        Assert.Equal(27m, (await ctx.ListaPrecios.FindAsync(1))!.PrecioA); // el precio general no cambia
    }
}
