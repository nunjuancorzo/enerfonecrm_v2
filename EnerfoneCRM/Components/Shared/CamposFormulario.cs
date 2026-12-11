using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace EnerfoneCRM.Components.Shared;

internal static class CamposFormulario
{
    private static readonly object Clave = new();

    internal static Dictionary<string, FieldIdentifier> Obtener(EditContext context)
    {
        if (!context.Properties.TryGetValue(Clave, out var campos))
        {
            campos = new Dictionary<string, FieldIdentifier>();
            context.Properties[Clave] = campos;
        }
        return (Dictionary<string, FieldIdentifier>)campos;
    }

    internal static Dictionary<string, object> Registrar(EditContext? context, FieldIdentifier field,
        IReadOnlyDictionary<string, object>? atributos)
    {
        var resultado = atributos == null ? new Dictionary<string, object>() : new Dictionary<string, object>(atributos);
        var nombre = resultado.TryGetValue("data-validation-field", out var valor) ? valor.ToString()! : field.FieldName;
        resultado["data-validation-field"] = nombre;
        if (context != null)
            Obtener(context)[nombre] = field;
        return resultado;
    }

    internal static void RenderizarError<T>(RenderTreeBuilder builder, Expression<Func<T>>? expresion)
    {
        if (expresion == null) return;
        builder.OpenComponent<ValidationMessage<T>>(1000);
        builder.AddAttribute(1001, nameof(ValidationMessage<T>.For), expresion);
        builder.AddAttribute(1002, "class", "text-danger");
        builder.CloseComponent();
    }
}

public class TextoValidado : InputText
{
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        AdditionalAttributes = CamposFormulario.Registrar(EditContext, FieldIdentifier, AdditionalAttributes);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        base.BuildRenderTree(builder);
        if (EditContext != null) CamposFormulario.RenderizarError(builder, ValueExpression);
    }
}

public class AreaTextoValidada : InputTextArea
{
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        AdditionalAttributes = CamposFormulario.Registrar(EditContext, FieldIdentifier, AdditionalAttributes);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        base.BuildRenderTree(builder);
        if (EditContext != null) CamposFormulario.RenderizarError(builder, ValueExpression);
    }
}

public class SelectorValidado<TValue> : InputSelect<TValue>
{
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        AdditionalAttributes = CamposFormulario.Registrar(EditContext, FieldIdentifier, AdditionalAttributes);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        base.BuildRenderTree(builder);
        if (EditContext != null) CamposFormulario.RenderizarError(builder, ValueExpression);
    }
}

public class NumeroValidado<TValue> : InputNumber<TValue>
{
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        AdditionalAttributes = CamposFormulario.Registrar(EditContext, FieldIdentifier, AdditionalAttributes);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        base.BuildRenderTree(builder);
        if (EditContext != null) CamposFormulario.RenderizarError(builder, ValueExpression);
    }
}

public class FechaValidada<TValue> : InputDate<TValue>
{
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        AdditionalAttributes = CamposFormulario.Registrar(EditContext, FieldIdentifier, AdditionalAttributes);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        base.BuildRenderTree(builder);
        if (EditContext != null) CamposFormulario.RenderizarError(builder, ValueExpression);
    }
}
