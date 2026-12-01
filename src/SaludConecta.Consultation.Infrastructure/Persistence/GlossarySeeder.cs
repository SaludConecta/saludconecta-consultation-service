using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SaludConecta.Consultation.Domain.Model.Entities;

namespace SaludConecta.Consultation.Infrastructure.Persistence;

public static class GlossarySeeder
{
    public static async Task SeedAsync(ConsultationDbContext context, CancellationToken cancellationToken = default)
    {
        var existingNormalized = await context.GlossaryEntries
            .Select(e => e.NormalizedTerm)
            .ToHashSetAsync(cancellationToken);

        var toAdd = new List<GlossaryEntry>();
        foreach (var (term, definition, synonyms) in DefaultTerms)
        {
            var normalized = Normalize(term);
            if (existingNormalized.Contains(normalized))
            {
                continue;
            }

            toAdd.Add(new GlossaryEntry
            {
                Id = Guid.NewGuid(),
                Term = term,
                NormalizedTerm = normalized,
                Definition = definition,
                SynonymsJson = JsonSerializer.Serialize(synonyms)
            });
            existingNormalized.Add(normalized);
        }

        if (toAdd.Count > 0)
        {
            await context.GlossaryEntries.AddRangeAsync(toAdd, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private static string Normalize(string text) => text.Trim().ToLowerInvariant()
        .Replace("á", "a").Replace("é", "e").Replace("í", "i")
        .Replace("ó", "o").Replace("ú", "u").Replace("ü", "u").Replace("ñ", "n");

    private static readonly (string Term, string Definition, string[] Synonyms)[] DefaultTerms =
    [
        ("Epicrisis", "Resumen médico elaborado al alta de una hospitalización o atención compleja que detalla el diagnóstico, los procedimientos realizados, la evolución y las indicaciones de seguimiento.", ["resumen de alta", "informe de alta"]),
        ("Referencia", "Documento mediante el cual un establecimiento de salud deriva a un paciente hacia otro establecimiento de mayor complejidad para evaluación o tratamiento especializado.", ["derivación", "hoja de referencia"]),
        ("Contrarreferencia", "Informe que emite el establecimiento receptor al concluir la atención de un paciente referido, devolviéndolo a su establecimiento de origen con indicaciones para continuar su cuidado.", ["retorno clínico"]),
        ("Glucosa", "Nivel de azúcar presente en la sangre, principal fuente de energía del organismo. Se mide habitualmente en mg/dL.", ["glicemia", "glucemia", "azúcar en sangre"]),
        ("Hemoglobina", "Proteína de los glóbulos rojos encargada de transportar oxígeno desde los pulmones hacia los tejidos del cuerpo.", ["Hb"]),
        ("Hemoglobina glicosilada", "Examen de sangre que refleja el nivel promedio de glucosa en sangre durante los últimos dos a tres meses.", ["HbA1c", "A1c", "hemoglobina glucosilada"]),
        ("Creatinina", "Sustancia de desecho producida por los músculos y filtrada por los riñones; su medición ayuda a evaluar la función renal.", ["creatinina sérica"]),
        ("Presión arterial", "Fuerza que ejerce la sangre contra las paredes de las arterias al circular; se expresa con dos valores: sistólica (máxima) y diastólica (mínima).", ["tensión arterial", "PA"]),
        ("Hipertensión arterial", "Elevación sostenida de la presión arterial por encima de los valores considerados normales.", ["HTA", "presión alta"]),
        ("Diabetes mellitus", "Afección crónica caracterizada por niveles elevados de glucosa en sangre debido a una producción insuficiente o uso ineficaz de insulina.", ["diabetes", "DM2"]),
        ("Hiperglucemia", "Nivel de glucosa en sangre por encima del rango de referencia normal.", ["azúcar alta"]),
        ("Hipoglucemia", "Nivel de glucosa en sangre por debajo del rango de referencia normal.", ["azúcar baja"]),
        ("Alergia medicamentosa", "Reacción anómala del sistema inmunológico frente a un medicamento específico, que puede variar desde erupciones cutáneas hasta reacciones graves.", ["alergia a medicamentos"]),
        ("Posología", "Indicación médica sobre la dosis, frecuencia y duración con la que debe administrarse un medicamento.", ["dosis", "pauta terapéutica"]),
        ("Diagnóstico", "Identificación de una condición o enfermedad realizada por un profesional de salud a partir de síntomas, examen físico y pruebas.", ["impresión diagnóstica"]),
        ("Antecedente clínico", "Registro de enfermedades previas, alergias, cirugías o tratamientos relevantes en la historia de un paciente.", ["historia previa"]),
        ("Anamnesis", "Información recopilada por el profesional de salud mediante preguntas al paciente sobre sus síntomas y antecedentes.", ["entrevista clínica"]),
        ("Atención ambulatoria", "Consulta o procedimiento médico realizado sin necesidad de internar al paciente en un hospital.", ["consulta externa"]),
        ("Hospitalización", "Internamiento de un paciente en un establecimiento de salud para recibir cuidados médicos continuos.", ["internamiento"]),
        ("Emergencia", "Situación clínica súbita que pone en riesgo inmediato la vida o la función de un órgano y requiere atención urgente.", ["urgencia mayor"]),
        ("Colesterol", "Sustancia grasa necesaria para el organismo que, en niveles elevados en sangre, aumenta el riesgo cardiovascular.", ["lípidos"]),
        ("Triglicéridos", "Tipo de grasa presente en la sangre que almacena energía; valores altos se asocian con mayor riesgo metabólico.", ["TG"]),
        ("Urea", "Compuesto derivado del metabolismo de las proteínas eliminado por los riñones, utilizado junto con la creatinina para evaluar la función renal.", ["BUN"]),
        ("Hemograma", "Análisis de sangre completo que cuantifica glóbulos rojos, glóbulos blancos y plaquetas.", ["biometría hemática", "CBC"]),
        ("Anemia", "Disminución de la concentración de hemoglobina o glóbulos rojos por debajo de los valores normales.", ["hemoglobina baja"]),
        ("Leucocitos", "Glóbulos blancos encargados de defender al organismo frente a infecciones.", ["glóbulos blancos"]),
        ("Plaquetas", "Fragmentos celulares de la sangre que participan en la coagulación para detener sangrados.", ["trombocitos"]),
        ("Rango de referencia", "Intervalo de valores considerados habituales para un examen de laboratorio en una población sana.", ["valores normales", "rango normal"]),
        ("Interconsulta", "Solicitud de opinión o evaluación a un profesional de otra especialidad médica.", ["evaluación especializada"]),
        ("Seguimiento clínico", "Control periódico realizado para vigilar la evolución de una condición de salud o la respuesta a un tratamiento.", ["control médico"]),
        ("Receta médica", "Documento emitido por un profesional autorizado que indica los medicamentos y su forma de administración.", ["prescripción"]),
        ("Adherencia terapéutica", "Grado en que el paciente cumple con las indicaciones médicas y la toma de sus medicamentos.", ["cumplimiento del tratamiento"]),
        ("Consentimiento informado", "Autorización libre y voluntaria que otorga el paciente para que un profesional acceda a su información clínica o realice un procedimiento.", ["autorización clínica"]),
        ("Procedencia del dato", "Información que identifica el establecimiento, la fecha, el autor y el estado de validación de un registro clínico.", ["origen del dato"]),
        ("Frecuencia cardíaca", "Número de latidos del corazón por minuto.", ["pulso", "FC"]),
        ("Frecuencia respiratoria", "Número de respiraciones que realiza una persona por minuto.", ["FR"]),
        ("Saturación de oxígeno", "Porcentaje de oxígeno transportado por la hemoglobina en la sangre.", ["SpO2", "oximetría"]),
        ("Índice de masa corporal", "Indicador que relaciona el peso y la estatura de una persona para estimar su estado nutricional.", ["IMC"]),
        ("Electrocardiograma", "Prueba no invasiva que registra la actividad eléctrica del corazón.", ["EKG", "ECG"]),
        ("Radiografía", "Estudio de imagen médica que utiliza rayos X para observar estructuras internas del cuerpo.", ["placa", "rayos X"]),
        ("Ecografía", "Estudio de imagen que emplea ondas sonoras de alta frecuencia para visualizar órganos y tejidos.", ["ultrasonido"]),
        ("Biopsia", "Toma de una pequeña muestra de tejido para analizarla en el laboratorio.", ["muestra histológica"]),
        ("Inmunización", "Proceso mediante el cual se fortalece la defensa del organismo contra enfermedades mediante vacunas.", ["vacunación"]),
        ("Efecto adverso", "Respuesta no deseada que puede presentarse tras el uso de un medicamento en dosis habituales.", ["reacción adversa", "RAM"]),
        ("Contraindicación", "Condición o factor que indica que un medicamento o procedimiento no debe aplicarse por el riesgo que implica.", ["restricción médica"]),
        ("Comorbilidad", "Presencia simultánea de dos o más enfermedades o condiciones de salud en una misma persona.", ["enfermedad asociada"]),
        ("Pronóstico", "Estimación médica sobre la probable evolución de una condición de salud.", ["evolución esperada"]),
        ("Signos vitales", "Mediciones básicas del funcionamiento corporal: temperatura, presión arterial, frecuencia cardíaca y respiratoria.", ["constantes vitales"]),
        ("Triage", "Proceso de clasificación rápida de pacientes en emergencia según la gravedad de su estado para priorizar la atención.", ["triaje"]),
        ("Historia clínica", "Documento legal y reservado que registra cronológicamente las atenciones, exámenes, diagnósticos y tratamientos de un paciente.", ["expediente clínico"])
    ];
}
