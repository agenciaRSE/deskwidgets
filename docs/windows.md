# Windows 11 · Win + W

[English](#english) · [Español](#español)

## Español

**Estado experimental.** Para el uso diario, la [instalación normal](../README.es.md#hoy) incluye el botón Hoy y funciona con el modo de desarrollador desactivado. No instala este proveedor ni cambia los widgets de Windows.

La carpeta `windows/` contiene un proveedor independiente para el panel original de Windows 11. Declara Correo, Sesiones y Noticias en tamaño mediano y grande. Las tres tarjetas consumen un resumen de Hoy. La configuración de cuentas y fuentes se hace en DeskWidgets.

| Comprobación | Resultado |
| --- | --- |
| Paquete MSIX | Compilado y validado con MakeAppx para ARM64 y x64 |
| Plantillas | Probadas con datos de ejemplo en español e inglés, con y sin sesión desbloqueada |
| Registro local de prueba | El catálogo de extensiones de Windows reconoció las tres definiciones |
| Galería de Win + W | Con el modo de desarrollador desactivado, las tarjetas locales no aparecieron. Quedan sin validar el anclaje, la activación del proveedor y las acciones en el panel de Microsoft |

Microsoft documenta el [modo de desarrollador para la distribución local de widgets](https://learn.microsoft.com/en-us/samples/microsoft/windowsappsdk-samples/widgets/#widgetprovider-app-distribution) y la alternativa de Microsoft Store. Un paquete registrado no garantiza que el selector de widgets lo acepte. El instalador de escritorio no cambia esa protección ni instala certificados.

El código de comunicación local está desactivado por defecto. En una instalación de desarrollo, la opción `today.windows=1` de `%APPDATA%\DeskWidgets\settings.ini` habilita las peticiones del proveedor al iniciar DeskWidgets. Hace falta abrir Hoy primero. El resumen temporal contiene alias de buzones, recuentos, actividad agregada y titulares. Excluye direcciones de cuenta, rutas de conectores, remitentes, asuntos, identificadores y títulos de sesión. Windows puede conservar la última tarjeta enviada. Las capturas del selector usan datos de ejemplo.

## English

**Experimental status.** For everyday use, the [regular desktop installation](../README.md#today) includes the optional Today button and works with Developer Mode off. It leaves Windows Widgets and system security settings untouched.

The separate `windows/` project declares three medium and large cards for the original Windows 11 board. Mail, sessions and news use the existing desktop profile. Manage inboxes and subscriptions in Today.

MakeAppx validated ARM64 and x64 packages. The English and Spanish templates passed tests with sample data in authenticated and locked contexts. The Windows extension catalog recognized all three definitions. With Developer Mode off, the local app did not appear in the Windows widget picker. Pinning, provider activation and interaction on the actual Microsoft board remain unverified. See [Microsoft's distribution requirements](https://learn.microsoft.com/en-us/samples/microsoft/windowsappsdk-samples/widgets/#widgetprovider-app-distribution).

### Building and testing

Use a Windows development machine with the .NET 8 SDK. The desktop app uses its existing .NET Framework compiler. Both projects can be built independently. Run the following from the repository root.

```powershell
dotnet run --project tests/ProviderTests.csproj -c Release
.\windows\build.ps1 -Architecture arm64 -Language es
.\windows\build.ps1 -Architecture x64 -Language en
```

The build produces a package under `windows/out/` for signing with a matching publisher. Supply the certificate subject with `-Publisher` when needed. The script uses the Windows SDK MakeAppx tool restored by NuGet, or a specific `-MakeAppx` path. It never deploys the package or installs a certificate. A matching .NET 8 runtime is required on the test PC.

For development testing, use the [Microsoft widget provider walkthrough](https://learn.microsoft.com/en-us/windows/apps/develop/widgets/implement-widget-provider-cs) on a dedicated test device. The optional `-LocalTest` build uses Microsoft's [unsigned testing identity](https://learn.microsoft.com/en-us/windows/msix/package/unsigned-package) and is unsuitable for distribution. Registering executable content with that identity requires administrative approval and affects the machine. Remove the test package from the relevant Windows profile when finished.

To test the local data connection, exit DeskWidgets, set `today.windows=1` in `%APPDATA%\DeskWidgets\settings.ini`, relaunch DeskWidgets and open Today once. Run `dotnet run --project tests/ProviderTests.csproj -c Release -- --live`. Remove the setting and restart DeskWidgets to turn the connection off.

The optional bridge provides a short-lived, per-user memory snapshot only on request. It includes inbox labels, counts, aggregate session activity and news headlines. Account addresses, connector paths, email headers, session identifiers and session titles are excluded. The host can cache the latest card. Picker previews use sample data.
