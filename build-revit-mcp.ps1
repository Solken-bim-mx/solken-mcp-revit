# ==============================================================================
#  build-revit-mcp.ps1 - Compilar el fork de Revit (solken-mcp-revit) sin dramas
#  ==============================================================================
#  Resuelve parte de la debilidad #3 del FODA (despliegue manual/fragil): el
#  ciclo de "agregar herramienta nueva" tenia 3 pasos manuales, y el de compilar
#  en si costo varios intentos fallidos el 2026-11-06 por friccion de entorno,
#  no de codigo (ver environment-gotchas.md y hoja-de-ruta-foda-solken-2026-11-04.md):
#
#   - Visual Studio 2022 no soporta compilar el target net10.0-windows7.0 (R27),
#     y ese fallo contamina el restore de NuGet para TODAS las configuraciones,
#     aunque solo se necesite compilar para Revit 2025 (R25). El SDK de .NET 10
#     SI esta instalado y funciona perfecto via "dotnet build" en linea de
#     comandos -- bypassa el gate de toolset de VS por completo.
#   - "dotnet build" de la SOLUCION completa (.sln) tambien falla por un error
#     preexistente y no relacionado en el target net48 (Revit 2020, "R20"):
#     ForgeTypeId no existe en esa epoca de la API. Hay que compilar el .csproj
#     especifico, no la solucion completa.
#   - El TargetFramework de este proyecto NO es una lista estatica usable con
#     "-f" -- se define por bloques condicionales segun la Configuration activa
#     (ej. Condition="$(Configuration.Contains('R25'))"). Hay que seleccionar
#     con "-c <Configuration>", nunca con "-f <tfm>".
#   - El target "DeployCommandSet" (AfterTargets="Build") ya copia el DLL+PDB+
#     command.json directo a la carpeta de AddIns de Revit cuando la
#     Configuration contiene "Debug" -- un build correcto YA ES el deploy, no
#     hace falta copiar nada a mano.
#   - Si Revit esta abierto, el build falla con MSB3026/MSB3027 (DLL bloqueado
#     por el proceso de Revit) -- hay que cerrarlo antes de compilar.
#
#  Este script encadena: verificar que Revit este cerrado -> compilar
#  RevitMCPCommandSet.csproj (y RevitMCPPlugin.csproj si existe) con el
#  Configuration correcto -> reportar exito/fallo claro.
#
#  Uso:
#    .\build-revit-mcp.ps1                  # usa R25 (Revit 2025) por default
#    .\build-revit-mcp.ps1 -RevitVersion R26
# ==============================================================================

param(
    [string]$RevitVersion = "R25",
    [string]$RepoPath = "C:\Users\carlo\repos\mcp-servers-for-revit"
)

$ErrorActionPreference = "Stop"
$Configuration = "Debug $RevitVersion"
$CommandSetProj = Join-Path $RepoPath "commandset\RevitMCPCommandSet.csproj"
$PluginProj = Join-Path $RepoPath "plugin\RevitMCPPlugin.csproj"

Write-Host "=== Build del fork de Revit (solken-mcp-revit) ===" -ForegroundColor Cyan
Write-Host "    Configuracion: $Configuration" -ForegroundColor Cyan

# --- 1. Verificar que Revit este cerrado --------------------------------------
Write-Host "1. Verificando que Revit este cerrado..." -ForegroundColor Yellow
$procesosRevit = Get-Process -Name "Revit" -ErrorAction SilentlyContinue
if ($procesosRevit) {
    Write-Host "   [X] Revit esta abierto (PID $($procesosRevit.Id -join ', '))." -ForegroundColor Red
    Write-Host "       Cierralo por completo antes de compilar -- el build falla" -ForegroundColor Red
    Write-Host "       al copiar el DLL porque Revit lo tiene bloqueado." -ForegroundColor Red
    exit 1
}
Write-Host "   [OK] Revit cerrado." -ForegroundColor Green

# --- 2. Verificar que el proyecto exista ---------------------------------------
if (-not (Test-Path $CommandSetProj)) {
    Write-Host "   [X] No se encontro $CommandSetProj" -ForegroundColor Red
    exit 1
}

# --- 3. Compilar RevitMCPCommandSet.csproj -------------------------------------
Write-Host "2. Compilando RevitMCPCommandSet.csproj ($Configuration)..." -ForegroundColor Yellow
& dotnet build $CommandSetProj -c $Configuration
$exitCommandSet = $LASTEXITCODE

if ($exitCommandSet -ne 0) {
    Write-Host "   [X] Fallo la compilacion de RevitMCPCommandSet.csproj (exit code $exitCommandSet)." -ForegroundColor Red
    Write-Host "       Revisa los errores de arriba -- si mencionan net48/ForgeTypeId u otro" -ForegroundColor Red
    Write-Host "       target distinto a $RevitVersion, es un problema preexistente no" -ForegroundColor Red
    Write-Host "       relacionado (ver cabecera del script); no deberia bloquear este build." -ForegroundColor Red
    exit 1
}
Write-Host "   [OK] RevitMCPCommandSet.csproj compilado. DLL desplegado automaticamente" -ForegroundColor Green
Write-Host "        a la carpeta de AddIns de Revit via el target DeployCommandSet." -ForegroundColor Green

# --- 4. Compilar RevitMCPPlugin.csproj, si existe ------------------------------
if (Test-Path $PluginProj) {
    Write-Host "3. Compilando RevitMCPPlugin.csproj ($Configuration)..." -ForegroundColor Yellow
    & dotnet build $PluginProj -c $Configuration
    $exitPlugin = $LASTEXITCODE
    if ($exitPlugin -ne 0) {
        Write-Host "   [X] Fallo la compilacion de RevitMCPPlugin.csproj (exit code $exitPlugin)." -ForegroundColor Red
        exit 1
    }
    Write-Host "   [OK] RevitMCPPlugin.csproj compilado." -ForegroundColor Green
} else {
    Write-Host "3. RevitMCPPlugin.csproj no encontrado en $PluginProj -- se omite (puede no" -ForegroundColor Yellow
    Write-Host "   requerir rebuild si no cambio)." -ForegroundColor Yellow
}

Write-Host "=== Build completo ===" -ForegroundColor Cyan
Write-Host "    Abre Revit y recarga el modelo para que tome el DLL nuevo -- los" -ForegroundColor Cyan
Write-Host "    add-ins solo cargan al iniciar Revit, no hay hot-reload." -ForegroundColor Cyan
Write-Host "    Antes de probar un comando MCP, confirma que no haya ningun cuadro" -ForegroundColor Yellow
Write-Host "    de dialogo modal abierto en Revit -- puede colgar toda la conexion" -ForegroundColor Yellow
Write-Host "    MCP (ver debilidad #10 del FODA, 2026-11-06)." -ForegroundColor Yellow
exit 0
