using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EnerfoneCRM.Tests;

public class ClienteDocumentoTests
{
    [Theory]
    [InlineData("12345678Z", "DNI", "Particular")]
    [InlineData("00000000T", "DNI", "Autonomo")]
    [InlineData(" 12345678z ", "DNI", "Particular")]
    [InlineData("X1234567L", "NIE", "Particular")]
    [InlineData("Y1234567X", "NIE", "Autonomo")]
    [InlineData("Z1234567R", "NIE", "Particular")]
    [InlineData("B12345674", "CIF", "Pyme")]
    [InlineData("P1234567D", "CIF", "Pyme")]
    [InlineData("N12345674", "CIF", "Pyme")]
    [InlineData("N1234567D", "CIF", "Pyme")]
    [InlineData("B00000000", "DNI", "Pyme")]
    public void AceptaDocumentosConFormatoYControlValidos(string documento, string tipo, string tipoCliente)
    {
        Assert.Empty(Validar(CrearCliente(documento, tipo, tipoCliente)));
    }

    [Theory]
    [InlineData("NOMBRE APELLIDOS", "DNI", "Autonomo")]
    [InlineData("12345678A", "DNI", "Particular")]
    [InlineData("1234567T", "DNI", "Particular")]
    [InlineData("12345678", "DNI", "Particular")]
    [InlineData("12345678Z0", "DNI", "Particular")]
    [InlineData("1234 5678Z", "DNI", "Particular")]
    [InlineData("12345678-Z", "DNI", "Particular")]
    [InlineData("X1234567L", "DNI", "Particular")]
    [InlineData("12345678Z", "NIE", "Particular")]
    [InlineData("X1234567A", "NIE", "Particular")]
    [InlineData("A1234567L", "NIE", "Particular")]
    [InlineData("B12345675", "CIF", "Pyme")]
    [InlineData("B1234567D", "CIF", "Pyme")]
    [InlineData("P12345674", "CIF", "Pyme")]
    [InlineData("I12345674", "CIF", "Pyme")]
    [InlineData("12345678Z", "CIF", "Pyme")]
    [InlineData("12345678Z", "Pasaporte", "Particular")]
    [InlineData("", "DNI", "Particular")]
    [InlineData(null, "DNI", "Particular")]
    public void RechazaDocumentosIncorrectosEnElCampoDelCliente(string? documento, string tipo, string tipoCliente)
    {
        var errores = Validar(CrearCliente(documento, tipo, tipoCliente));
        Assert.Contains(errores, error => error.MemberNames.Contains(nameof(Cliente.DniCif)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ElServicioRechazaElDocumentoAntesDeAccederALaBaseDeDatos(bool actualizar)
    {
        var provider = new DbContextProvider(new ConfigurationBuilder().Build(), new HttpContextAccessor());
        var service = new ClienteService(provider);
        var cliente = CrearCliente("NOMBRE APELLIDOS", "DNI", "Autonomo");

        var resultado = actualizar ? await service.ActualizarAsync(cliente) : await service.CrearAsync(cliente);

        Assert.False(resultado.exito);
        Assert.Contains("carácter de control", resultado.mensaje);
        Assert.DoesNotContain("Error al", resultado.mensaje);
    }

    private static List<ValidationResult> Validar(Cliente cliente)
    {
        var errores = new List<ValidationResult>();
        Validator.TryValidateObject(cliente, new ValidationContext(cliente), errores, true);
        return errores;
    }

    private static Cliente CrearCliente(string? documento, string tipo, string tipoCliente) => new()
    {
        TipoCliente = tipoCliente,
        TipoDocumentoIdentidad = tipo,
        DniCif = documento,
        Nombre = "Cliente de prueba",
        Email = "cliente@example.com",
        Telefono = "600000000",
        TipoVia = "CALLE",
        Direccion = "Prueba",
        Numero = "1",
        CodigoPostal = "28001",
        Poblacion = "Madrid",
        Provincia = "Madrid",
        Iban = "ES0000000000000000000000",
        Nacionalidad = "Española",
        Representante = "Representante de prueba",
        Dni = "12345678Z",
        Cnae = "0000"
    };
}
