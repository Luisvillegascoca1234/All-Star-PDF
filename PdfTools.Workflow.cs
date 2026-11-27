using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AllStarPdf;

internal static partial class PdfTools
{
    internal static void ValidateWorkflow(string configuration) => _ = ParseWorkflow(configuration);

    internal static void RunWorkflow(string source, string configuration, string destination)
    {
        var steps = ParseWorkflow(configuration);
        string work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "AllStarPdf-Workflow-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            WriteOutput(destination, new[] { source }, temporary =>
            {
                string current = source;
                for (int index = 0; index < steps.Count; index++)
                {
                    string next = Path.Combine(work, $"paso-{index}.pdf");
                    var step = steps[index];
                    switch (step.Tool)
                    {
                        case "comprimir": CompressWithProfile(current, next, 0); break;
                        case "numerar": AddPageNumbers(current, next); break;
                        case "marca": AddWatermark(current, step.Option, next); break;
                        case "recortar": CropMargins(current, step.Option, next); break;
                        case "ocr": RecognizeText(current, next, step.Option); break;
                    }

                    if (index > 0)
                        File.Delete(current);
                    current = next;
                }

                File.Copy(current, temporary);
            });
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static List<(string Tool, string Option)> ParseWorkflow(string configuration)
    {
        var steps = new List<(string Tool, string Option)>();
        var lines = configuration.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim()).Where(line => line.Length != 0);
        foreach (string line in lines)
        {
            string[] pair = line.Split(new[] { '|' }, 2);
            string tool = pair[0].Trim().ToLowerInvariant();
            string option = pair.Length == 2 ? pair[1].Trim() : "";
            bool valid = tool switch
            {
                "comprimir" or "numerar" => option.Length == 0,
                "marca" or "recortar" => option.Length > 0,
                "ocr" => option is "spa" or "eng" or "spa+eng",
                _ => false
            };
            if (!valid)
                throw new ArgumentException($"El paso {steps.Count + 1} no es válido. Usa comprimir, numerar, marca | texto, recortar | mm u ocr | spa.");
            if (steps.Count == 20)
                throw new ArgumentException("Un flujo admite hasta 20 pasos.");
            steps.Add((tool, option));
        }

        if (steps.Count == 0)
            throw new ArgumentException("Incluye al menos un paso para crear un flujo.");
        return steps;
    }
}
