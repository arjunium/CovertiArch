using System.Diagnostics;
using System.Runtime.InteropServices;
using CovertiArch.Core.Models;
using PdfSharp.Pdf.IO;

namespace CovertiArch.Core.Services;

public enum OfficeEngine { Automatic, MicrosoftOffice, LibreOffice }

public static class OfficePdf
{
    private static string? ApplicationFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".doc" or ".docx" => "Word.Application",
        ".xls" or ".xlsx" => "Excel.Application",
        ".ppt" or ".pptx" => "PowerPoint.Application",
        _ => null
    };

    public static bool Supports(string path) => ApplicationFor(path) != null;

    public static Task<ProcessResult> ConvertAsync(string source, string folder, OfficeEngine engine, CancellationToken token)
        => Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            var id = ApplicationFor(source);
            if (id == null) return ProcessResult.Fail("Choose a Word, Excel or PowerPoint file.");
            string temp = Directory.CreateTempSubdirectory("CovertiArch-").FullName;
            try
            {
                source = Path.GetFullPath(source);
                string name = Path.GetFileNameWithoutExtension(source) + ".pdf";
                string export = Path.Combine(temp, name);
                string? error = null;
                if (engine != OfficeEngine.LibreOffice)
                {
                    try { await MicrosoftAsync(id, source, export, token); }
                    catch (Exception ex) when (ex is not OperationCanceledException && engine == OfficeEngine.Automatic)
                    {
                        error = ex.Message;
                        File.Delete(export);
                    }
                }
                token.ThrowIfCancellationRequested();
                if (!File.Exists(export))
                {
                    if (engine == OfficeEngine.MicrosoftOffice) throw new IOException("Office did not export a PDF.");
                    string? exe = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
                        .Select(root => Path.Combine(Environment.GetFolderPath(root), @"LibreOffice\program\soffice.com"))
                        .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
                            .Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, "soffice.com")))
                        .FirstOrDefault(File.Exists);
                    if (exe == null) return ProcessResult.Fail($"{error} LibreOffice was not found. Install the matching Office app or LibreOffice.".Trim());
                    var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
                    foreach (string arg in new[] { "-env:UserInstallation=" + new Uri(Path.Combine(temp, "profile")).AbsoluteUri,
                        "--headless", "--norestore", "--convert-to", "pdf", "--outdir", temp, source })
                        start.ArgumentList.Add(arg);
                    using var process = Process.Start(start) ?? throw new IOException("Could not start LibreOffice.");
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromMinutes(5));
                    try { await process.WaitForExitAsync(timeout.Token); }
                    catch (OperationCanceledException)
                    {
                        if (!process.HasExited) process.Kill(true);
                        token.ThrowIfCancellationRequested();
                        throw new TimeoutException("LibreOffice conversion timed out.");
                    }
                    if (process.ExitCode != 0 || !File.Exists(export)) throw new IOException("LibreOffice could not export this document.");
                }
                using (var check = PdfReader.Open(export, PdfDocumentOpenMode.Import))
                    if (check.PageCount == 0) throw new InvalidDataException("Office produced an empty PDF.");
                Directory.CreateDirectory(folder);
                string path = FileNameUtil.GetUniquePath(Path.Combine(folder, name));
                using var input = File.OpenRead(export);
                PdfFiles.Write(path, input.CopyTo, token);
                return ProcessResult.Ok(path);
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch (IOException) { }
            }
        }, token);

    // Office automation needs an STA and can block until the current export finishes.
    private static Task MicrosoftAsync(string id, string source, string export, CancellationToken token)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            dynamic? app = null, docs = null, doc = null;
            bool presentation = id == "PowerPoint.Application";
            int? security = null;
            Exception? failure = null;
            try
            {
                token.ThrowIfCancellationRequested();
                var type = Type.GetTypeFromProgID(id) ?? throw new InvalidOperationException($"{id.Split('.')[0]} is not installed.");
                app = Activator.CreateInstance(type)!;
                security = (int)app.AutomationSecurity;
                app.AutomationSecurity = 3; // msoAutomationSecurityForceDisable
                if (presentation)
                {
                    docs = app.Presentations;
                    doc = docs.Open(source, -1, 0, 0);
                    token.ThrowIfCancellationRequested();
                    doc.SaveAs(export, 32);
                }
                else if (id == "Word.Application")
                {
                    app.DisplayAlerts = 0;
                    docs = app.Documents;
                    doc = docs.Open(source, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Visible: false);
                    token.ThrowIfCancellationRequested();
                    doc.ExportAsFixedFormat(export, 17);
                }
                else
                {
                    app.DisplayAlerts = false;
                    docs = app.Workbooks;
                    doc = docs.Open(source, UpdateLinks: 0, ReadOnly: true, IgnoreReadOnlyRecommended: true, AddToMru: false);
                    token.ThrowIfCancellationRequested();
                    doc.ExportAsFixedFormat(0, export);
                }
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                try { if (presentation) doc?.Close(); else doc?.Close(false); } catch (Exception ex) { failure ??= ex; }
                try { if (security.HasValue) app!.AutomationSecurity = security.Value; } catch (Exception ex) { failure ??= ex; }
                // PowerPoint can return a shared instance. Never quit the user's workspace.
                try { if (!presentation) app?.Quit(); } catch (Exception ex) { failure ??= ex; }
                foreach (object? obj in new object?[] { doc, docs, app })
                    if (obj != null && Marshal.IsComObject(obj))
                        try { Marshal.ReleaseComObject(obj); } catch (InvalidComObjectException) { }
            }
            if (failure != null) done.TrySetException(failure);
            else done.TrySetResult();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
