using Microsoft.AspNetCore.Components.Forms;

namespace EnerfoneCRM.Services;

internal static class LecturaArchivosAdjuntos
{
    private const long TamanoMaximo = 10 * 1024 * 1024;

    internal static async Task<List<(string nombreArchivo, byte[] contenido)>> LeerAsync(InputFileChangeEventArgs e)
    {
        var archivos = e.GetMultipleFiles(e.FileCount);
        if (archivos.Any(archivo => archivo.Size > TamanoMaximo))
            throw new InvalidOperationException("El archivo no debe superar los 10MB");

        var resultado = new List<(string nombreArchivo, byte[] contenido)>();
        foreach (var archivo in archivos)
        {
            using var ms = new MemoryStream();
            await archivo.OpenReadStream(TamanoMaximo).CopyToAsync(ms);
            resultado.Add((archivo.Name, ms.ToArray()));
        }

        return resultado;
    }
}
