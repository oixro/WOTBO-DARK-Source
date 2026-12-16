using System;
using System.IO;
using System.Text;

namespace WOTBO.Services.Network
{
    internal sealed class UpdateInstallScriptOptions
    {
        public string TargetPath { get; set; }
        public string NewPath { get; set; }
        public string ExpectedHash { get; set; }
        public string ErrorPath { get; set; }
        public string UpdateDir { get; set; }
        public string ChangePath { get; set; }
        public bool HasChangeLog { get; set; }
        public string ContextPath { get; set; }
        public int ParentPid { get; set; }
    }

    /// <summary>
    /// Генерация PowerShell-скрипта установки обновления. Вынесено отдельно,
    /// чтобы проверить BOM, экранирование путей и правила бэкапа без запуска
    /// реального обновления.
    /// </summary>
    internal static class UpdateInstallScript
    {
        public static bool IsUpdateTempDirectory(string preparedDirectory, string tempRoot)
        {
            if (string.IsNullOrWhiteSpace(preparedDirectory) || string.IsNullOrWhiteSpace(tempRoot))
            {
                return false;
            }

            try
            {
                string temp = TrimEnd(Path.GetFullPath(tempRoot));
                string directory = TrimEnd(Path.GetFullPath(preparedDirectory));
                string parent = TrimEnd(Path.GetDirectoryName(directory) ?? string.Empty);
                string name = Path.GetFileName(directory);

                return string.Equals(parent, temp, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(name)
                    && name.StartsWith("wotbo-update-", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static byte[] EncodeScript(string script)
        {
            var encoding = new UTF8Encoding(true);
            byte[] body = encoding.GetBytes(script ?? string.Empty);
            byte[] preamble = encoding.GetPreamble();
            var result = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
            return result;
        }

        public static void WriteScript(string path, string script)
        {
            File.WriteAllBytes(path, EncodeScript(script));
        }

        public static string Build(UpdateInstallScriptOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));

            string targetPath = Path.GetFullPath(options.TargetPath ?? string.Empty);
            string newPath = Path.GetFullPath(options.NewPath ?? string.Empty);
            string updateDir = Path.GetFullPath(options.UpdateDir ?? string.Empty);
            string processName = Path.GetFileNameWithoutExtension(targetPath);

            string contextPath = string.Empty;
            bool contextEnabled = false;
            if (!string.IsNullOrWhiteSpace(options.ContextPath))
            {
                string fullContext = Path.GetFullPath(options.ContextPath);
                if (!string.Equals(fullContext, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    contextPath = fullContext;
                    contextEnabled = true;
                }
            }

            var text = new StringBuilder();
            text.AppendLine("$ErrorActionPreference = 'Stop'");
            text.AppendLine("$target = " + PsQuote(targetPath));
            text.AppendLine("$new = " + PsQuote(newPath));
            text.AppendLine("$backup = \"$target.bak\"");
            text.AppendLine("$context = " + PsQuote(contextPath));
            text.AppendLine("$contextBackup = \"$context.bak\"");
            text.AppendLine("$contextEnabled = " + (contextEnabled ? "$true" : "$false"));
            text.AppendLine("$hash = " + PsQuote(options.ExpectedHash ?? string.Empty));
            text.AppendLine("$log = " + PsQuote(options.ErrorPath ?? string.Empty));
            text.AppendLine("$scriptDir = " + PsQuote(updateDir));
            text.AppendLine("$changeFile = " + PsQuote(options.ChangePath ?? string.Empty));
            text.AppendLine("$hasChange = " + (options.HasChangeLog ? "$true" : "$false"));
            text.AppendLine("$parentPid = " + options.ParentPid.ToString(System.Globalization.CultureInfo.InvariantCulture));
            text.AppendLine("$backupReady = $false");
            text.AppendLine("$contextBackupReady = $false");
            text.AppendLine("try {");
            text.AppendLine("  $p = Get-Process -Id $parentPid -ErrorAction SilentlyContinue");
            text.AppendLine("  if ($p) { $p.WaitForExit(15000) | Out-Null }");
            text.AppendLine("  Get-Process -Name " + PsQuote(processName) + " -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue");
            text.AppendLine("  Start-Sleep -Milliseconds 500");
            text.AppendLine("  if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }");
            text.AppendLine("  if (Test-Path -LiteralPath $target) {");
            text.AppendLine("    Copy-Item -LiteralPath $target -Destination $backup -Force");
            text.AppendLine("    $backupReady = $true");
            text.AppendLine("  }");
            text.AppendLine("  $updateContext = $false");
            text.AppendLine("  if ($contextEnabled -and (Test-Path -LiteralPath $context)) {");
            text.AppendLine("    $updateContext = $true");
            text.AppendLine("    if (Test-Path -LiteralPath $contextBackup) { Remove-Item -LiteralPath $contextBackup -Force -ErrorAction SilentlyContinue }");
            text.AppendLine("    Copy-Item -LiteralPath $context -Destination $contextBackup -Force");
            text.AppendLine("    $contextBackupReady = $true");
            text.AppendLine("  }");
            text.AppendLine("  for ($i = 0; $i -lt 20; $i++) {");
            text.AppendLine("    try { Copy-Item -LiteralPath $new -Destination $target -Force; break }");
            text.AppendLine("    catch { Start-Sleep -Milliseconds 500 }");
            text.AppendLine("  }");
            text.AppendLine("  if (-not (Test-Path -LiteralPath $target)) { throw 'target not found after copy' }");
            text.AppendLine("  $actual = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()");
            text.AppendLine("  if ($actual -ne $hash.ToLowerInvariant()) { throw \"hash mismatch: $actual\" }");
            text.AppendLine("  if ($updateContext) {");
            text.AppendLine("    for ($i = 0; $i -lt 20; $i++) {");
            text.AppendLine("      try { Copy-Item -LiteralPath $new -Destination $context -Force; break }");
            text.AppendLine("      catch { Start-Sleep -Milliseconds 500 }");
            text.AppendLine("    }");
            text.AppendLine("    if (-not (Test-Path -LiteralPath $context)) { throw 'context target not found after copy' }");
            text.AppendLine("    $contextActual = (Get-FileHash -LiteralPath $context -Algorithm SHA256).Hash.ToLowerInvariant()");
            text.AppendLine("    if ($contextActual -ne $hash.ToLowerInvariant()) { throw \"context hash mismatch: $contextActual\" }");
            text.AppendLine("  }");
            text.AppendLine("  if ($hasChange -and (Test-Path -LiteralPath $changeFile)) { Copy-Item -LiteralPath $changeFile -Destination (Join-Path (Split-Path -Parent $target) 'lastchange.json') -Force }");
            text.AppendLine("  Start-Process -FilePath $target -WorkingDirectory (Split-Path -Parent $target)");
            text.AppendLine("  Start-Process -FilePath 'cmd.exe' -ArgumentList ('/c ping -n 2 127.0.0.1 >nul & rmdir /s /q \"' + $scriptDir + '\"') -WorkingDirectory (Split-Path -Parent $scriptDir) -WindowStyle Hidden");
            text.AppendLine("} catch {");
            text.AppendLine("  if ($contextBackupReady -and (Test-Path -LiteralPath $contextBackup)) {");
            text.AppendLine("    try { Copy-Item -LiteralPath $contextBackup -Destination $context -Force } catch {}");
            text.AppendLine("  }");
            text.AppendLine("  if ($backupReady -and (Test-Path -LiteralPath $backup)) {");
            text.AppendLine("    try { Copy-Item -LiteralPath $backup -Destination $target -Force } catch {}");
            text.AppendLine("  }");
            text.AppendLine("  try { $_ | Out-String | Set-Content -LiteralPath $log -Encoding UTF8 } catch {}");
            text.AppendLine("  if (Test-Path -LiteralPath $target) { Start-Process -FilePath $target -WorkingDirectory (Split-Path -Parent $target) }");
            text.AppendLine("}");
            return text.ToString();
        }

        private static string TrimEnd(string path)
        {
            return (path ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static string PsQuote(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }
    }
}
