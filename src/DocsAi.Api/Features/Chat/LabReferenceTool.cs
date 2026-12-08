using System.ComponentModel;
using Microsoft.Extensions.AI;

namespace DocsAi.Api.Features.Chat;

/// <summary>
/// A tool the model can call: general adult reference ranges for common lab tests, so the answer
/// uses known numbers instead of the model's memory. Values are general guidance, not a lab's own ranges.
/// </summary>
public sealed class LabReferenceTool
{
    public const string Name = "get_reference_range";

    private readonly Dictionary<string, LabReferenceRange> _ranges = new(StringComparer.OrdinalIgnoreCase)
    {
        ["glucosa"] = new("Glucosa en ayunas", "70 a 99 mg/dL"),
        ["hba1c"] = new("Hemoglobina glicosilada (HbA1c)", "menos de 5,7 %"),
        ["colesterol"] = new("Colesterol total", "menos de 200 mg/dL"),
        ["ldl"] = new("Colesterol LDL", "menos de 100 mg/dL"),
        ["hdl"] = new("Colesterol HDL", "40 mg/dL o más en hombres, 50 mg/dL o más en mujeres"),
        ["trigliceridos"] = new("Triglicéridos", "menos de 150 mg/dL"),
        ["hemoglobina"] = new("Hemoglobina", "13,5 a 17,5 g/dL en hombres, 12,0 a 15,5 g/dL en mujeres"),
        ["tsh"] = new("TSH (tiroides)", "0,4 a 4,0 mUI/L"),
    };

    public AIFunction AsAIFunction() => AIFunctionFactory.Create(GetReferenceRange, Name);

    [Description("Devuelve el rango de referencia general en adultos de un análisis de laboratorio.")]
    public LabReferenceRange GetReferenceRange(
        [Description("El análisis, en minúsculas y sin tildes: glucosa, hba1c, colesterol, ldl, hdl, trigliceridos, hemoglobina o tsh.")]
        string test) =>
        _ranges.TryGetValue(test.Trim(), out var range)
            ? range
            : new LabReferenceRange(test, "No tengo un rango de referencia para este análisis.");
}

public sealed record LabReferenceRange(string Test, string Range)
{
    public string Note { get; init; } = "Valores orientativos: el rango de tu laboratorio puede ser distinto.";
}
