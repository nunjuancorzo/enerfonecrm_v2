using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace EnerfoneCRM.Tests;

public class LecturaArchivosAdjuntosTests
{
    [Fact]
    public async Task LeeSeleccionMultipleYCargasPosterioresSinPerderContenido()
    {
        var pendientes = new List<(string nombreArchivo, byte[] contenido)>();
        pendientes.AddRange(await LecturaArchivosAdjuntos.LeerAsync(new InputFileChangeEventArgs(new IBrowserFile[]
        {
            new Archivo("anverso.jpg", new byte[] { 1 }),
            new Archivo("reverso.jpg", new byte[] { 2 })
        })));
        pendientes.AddRange(await LecturaArchivosAdjuntos.LeerAsync(new InputFileChangeEventArgs(new IBrowserFile[]
        {
            new Archivo("factura.pdf", new byte[] { 3 })
        })));

        Assert.Collection(pendientes,
            archivo => { Assert.Equal("anverso.jpg", archivo.nombreArchivo); Assert.Equal(new byte[] { 1 }, archivo.contenido); },
            archivo => { Assert.Equal("reverso.jpg", archivo.nombreArchivo); Assert.Equal(new byte[] { 2 }, archivo.contenido); },
            archivo => { Assert.Equal("factura.pdf", archivo.nombreArchivo); Assert.Equal(new byte[] { 3 }, archivo.contenido); });
    }

    [Fact]
    public async Task RechazaSeleccionSiUnArchivoSuperaElLimite()
    {
        var seleccion = new InputFileChangeEventArgs(new IBrowserFile[]
        {
            new Archivo("valido.pdf", new byte[] { 1 }),
            new Archivo("grande.pdf", Array.Empty<byte>(), 10 * 1024 * 1024 + 1)
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => LecturaArchivosAdjuntos.LeerAsync(seleccion));
    }

    private sealed class Archivo(string nombre, byte[] contenido, long? tamano = null) : IBrowserFile
    {
        public string Name => nombre;
        public DateTimeOffset LastModified => DateTimeOffset.MinValue;
        public long Size => tamano ?? contenido.Length;
        public string ContentType => "application/octet-stream";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
            => new MemoryStream(contenido, writable: false);
    }
}
