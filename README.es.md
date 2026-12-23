# DeskWidgets

*[Read in English](README.md)*

Seis widgets nativos de escritorio para Windows 10/11 y el panel Hoy comparten un proceso. Se compilan con el compilador de C# incluido en .NET Framework 4.8.

**Nuevo en la versión 1.9.0** · [Hoy](#hoy) identifica el agente y la sesión en cada aviso. Si varias sesiones terminan juntas, recibes los avisos por separado. Nexo 0.4 también indica qué consulta o sesión de Comparar ha terminado.

*Vista previa del nuevo diseño con datos de ejemplo.*

![Los seis widgets de DeskWidgets en tres columnas](docs/widgets.es.png)

| Widget | Qué muestra |
|---|---|
| **Conexión** | SSID, estándar Wi-Fi, banda y canal, señal en % y dBm, velocidad de enlace, descarga/subida en vivo con gráfica de 60 s, latencia a 1.1.1.1, jitter, pérdida de paquetes, latencia al router, dispositivos en la red y test de velocidad bajo demanda (Cloudflare). |
| **Sistema** | CPU (mismo % que el Administrador de tareas, GHz actuales), RAM, GPU, actividad de disco y MB/s, espacio de cada unidad, tiempo encendido, procesos y batería. Incluye **cerrar apps pesadas** y **análisis con Claude**. |
| **CPU** | Uso y frecuencia, media y pico de las últimas 60 muestras, carga por procesador lógico y cuatro grupos de procesos con mayor consumo. |
| **Codex** | Límites de Codex del plan de ChatGPT, próxima renovación de cada límite, tokens locales de hoy, 7 y 30 días y gráfica de 14 días. |
| **Claude** | Consumo de Claude Code: tokens de hoy/semana/mes, coste equivalente a precios API, gráfica de 14 días, y barras de progreso de los límites de **5 h** y **semanal** del plan. |
| **Kimi** | Consumo de Kimi Code: límites del plan de 5 horas y semanal o mensual, tokens locales de hoy, 7 y 30 días y gráfico de 14 días. |
| **Memoria** | Para cuando hace falta liberar RAM: uso y memoria comprometida con gráfica de 10 min, lo que más ocupa agrupado como tú lo reconoces (Chrome, cada sesión de Claude Code con sus MCP, Claude Desktop, apps con WebView2, navegadores de agent-browser, MCP huérfanos), y acciones para cerrarlo, **pausar kDrive** 30 min / 1 h / 2 h y **apagar o encender las extensiones de Chrome**. |

## Hoy

Para abrir **Hoy** con un clic desde la barra, haz clic derecho en el icono de DeskWidgets en la bandeja y activa **Botón Hoy en la barra de tareas**. Aparece en el hueco izquierdo de las barras centradas si hay espacio y el botón Widgets de Microsoft está oculto. Vuelve a pulsarlo para cerrar el panel.

También puedes usar el icono de la bandeja, **Sistema**, el acceso directo de Inicio o **Ctrl + Alt + W** si está disponible. **Esc** cierra el panel y **F5** actualiza los datos.

![Panel Hoy con correo, sesiones y actualidad de ejemplo](docs/today-es.png)

- **Correo** empieza sin cuentas. En **Preferencias → Mis cuentas** puedes añadir hasta cuatro buzones. Gmail muestra el contador de la pestaña Recibidos abierta. IMAP requiere un conector local ya configurado. [Cómo añadir las cuentas](docs/today.md#correo-en-este-equipo).
- **Sesiones** muestra la actividad de Codex y Claude Code. Los avisos muestran el nombre de la sesión o un identificador breve al terminar el turno o necesitar tu respuesta. Pulsa el contador para ver solo las activas.
- **Actualidad** empieza con IA, SEO, GEO, desarrollo web, herramientas y proyectos. Desde **Preferencias → Mis temas** puedes desactivar cualquiera y añadir hasta ocho fuentes propias en **Mis fuentes RSS**.

Los avisos se activan al abrir Hoy por primera vez. Puedes silenciar el correo y las sesiones por separado. [Controles, privacidad y límites](docs/today.md#hoy).

**Win + W** conserva el panel original de Windows. La instalación normal de DeskWidgets no modifica ese panel ni requiere el modo de desarrollador. [Acerca del proveedor experimental de Windows 11](docs/windows.md#español).

## Ordenar widgets

Pulsa **Ordenar** en **Sistema** o abre **Ordenar widgets…** con el botón derecho en el icono de DeskWidgets de la bandeja de Windows. La segunda opción también funciona si el panel Sistema está oculto.

![Selector de pantalla, separación y posición de los widgets](docs/arrange.es.png)

1. Si tienes varios monitores, elige una pantalla o **Todas**. Las miniaturas usan los colores y tamaños de tus widgets visibles.
2. Deja **Auto** para que la separación se ajuste al alto útil de cada pantalla. Para fijarla entre 4 y 64 px, pulsa **−** o **+**. Cada clic cambia 4 px. Mantén **Mayús** para ir de 1 en 1 px.
3. Pulsa **Izquierda** o **Derecha** para agruparlos en columnas junto a ese borde, **Centro** para centrar el conjunto o **Repartidos** para separarlos a lo ancho y alto de la pantalla.

Hasta que elijas una posición, solo cambia la vista previa. Si falta espacio, el selector indica en ámbar la distancia elegida y la que cabe, por ejemplo **64→19 px**. DeskWidgets guarda tu preferencia por si aumenta el espacio disponible. En **Repartidos**, la separación también ajusta los márgenes y el espacio restante se reparte entre los widgets.

**Deshacer** recupera las posiciones, los tamaños y la separación anteriores. También puedes usar las flechas y **Enter** en el selector, **Ctrl+Z** para deshacer o **Esc** para cerrar sin mover nada.

La distribución se guarda y se adapta al espacio disponible en cada pantalla. Al arrastrar un widget vuelves a la colocación manual. Si un monitor se desconecta y deja algún widget fuera del escritorio, DeskWidgets vuelve a colocar los paneles visibles dentro de la pantalla.

## CPU

El **widget de CPU** se puede mostrar y fijar por separado desde el menú y la chincheta. Cada barra representa un procesador lógico. La lista agrupa por nombre de ejecutable y mide tiempo de CPU durante 1,5 s cada 4 s, como porcentaje de la capacidad total. Puede diferir del indicador general, que tiene en cuenta la frecuencia cuando Windows lo permite.

![Widget de CPU con datos de ejemplo](docs/cpu.es.png)

## Codex

Actívalo en **Sistema → Widgets visibles → Codex**. Está oculto por defecto. Pulsa el robot para que salte y actualice la lectura local. Si desactivas las animaciones de Windows, la cara sigue cambiando y puedes seguir pulsándolo.

El robot se guía por el porcentaje de uso más alto entre los límites vigentes. Sonríe por debajo del 40 %, se concentra al 40 %, suda al 75 %, se alarma al 90 % y se duerme al 100 %. Si no hay lecturas vigentes, se ve gris.

![Expresiones del robot de Codex según el consumo](docs/codex-moods.png)

Los porcentajes muestran cuánto has consumido de cada límite. La hora de la cabecera corresponde al último registro de Codex. Pulsar el robot vuelve a leer los archivos locales sin hacer una consulta a tu cuenta. Si el límite caduca, el widget espera otra lectura y evita mostrar un cero ficticio.

Mientras está visible, revisa cada 15 segundos los eventos de consumo de los archivos JSONL en %USERPROFILE%\.codex\sessions y archived_sessions (o CODEX_HOME). Solo suma la actividad registrada en este equipo, incluida la de otras cuentas del mismo perfil de Windows. La entrada en caché forma parte de la entrada. El total se toma del contador que registra Codex. Los periodos siguen los días locales e incluyen hoy. Las conversaciones normales de ChatGPT quedan fuera. Este panel no necesita claves ni envía conversaciones a ningún servicio.

![Widget de Codex con datos de ejemplo](docs/codex.es.png) ![Un único límite semanal con el porcentaje disponible y la fecha de reinicio](docs/codex-single.es.png)

## Kimi

Instala Kimi Code e inicia sesión con `kimi login`. Los totales salen de `%USERPROFILE%\.kimi-code\sessions` en este PC. Los límites salen de la API de Kimi con la sesión que guarda el CLI. Esa sesión dura 15 minutos: si no usas Kimi Code, el widget ejecuta `kimi web --json` unos 3 segundos, como mucho cada 30 minutos, para que el CLI la renueve. Pulsa el gato para renovar y actualizar al momento.

## Idioma

Los widgets siguen el idioma de Windows: **español** si está en español, catalán, gallego o euskera, e **inglés** en cualquier otro caso. Los decimales siguen el formato regional de Windows.

Para forzar uno, sal de los widgets, añade la línea `lang=en` o `lang=es` a `%APPDATA%\DeskWidgets\settings.ini` y vuelve a abrirlos.

## Requisitos

- **Windows 10 o 11** (incluye .NET Framework 4.8, así que `csc.exe` ya está presente — no hace falta instalar nada).
- **PowerShell** (el de serie en Windows).

Los widgets de **Conexión** y **Sistema** funcionan sin nada más. Lo relacionado con Claude depende de lo que tengas instalado:

| Función | Qué necesita |
|---|---|
| Tokens y coste de hoy/semana/mes, gráfica de 14 días | [Claude Code](https://claude.com/claude-code) usado en esta máquina. El widget lee sus transcripts locales (`%USERPROFILE%\.claude\projects`); no necesita sesión abierta, API key ni plugins. |
| Barras de límite de **5 h** y **semanal** | Claude Code con una **suscripción** (Pro/Max) y el plugin **`sub-meter`** de [better-claude](https://github.com/midudev/better-claude). Con API key no hay límites que mostrar. |
| **Analizar con Claude** | Claude Code con sesión iniciada y el comando `claude` como `claude.exe` en el `PATH` (lo deja así el instalador nativo). |
| Sesiones de Claude Code en el widget de memoria | Claude Code reciente: el widget lee `%USERPROFILE%\.claude\sessions\<pid>.json` (proyecto, estado `idle`/`busy`). Sin ese fichero la sesión sale como «claude &lt;pid&gt;» y no se puede cerrar. |
| Apagar/encender extensiones de Chrome | La extensión [Disable All Extensions](https://chromewebstore.google.com/detail/disable-all-extensions/ailfldpmpboolaihojfagmmfbhcgohne) en el perfil principal de Chrome, con un atajo de teclado (ver [Uso](#uso)). |

Sin esas piezas el widget no falla: muestra ceros o «sin datos» en lo que falte.

### Configurar Claude Code (opcional)

1. Instala Claude Code con el instalador nativo e inicia sesión:
   ```powershell
   irm https://claude.ai/install.ps1 | iex
   claude
   ```
   Comprueba que `where.exe claude` devuelve un `claude.exe`. Si lo instalaste con `npm`, el comando es `claude.cmd` y el botón **Analizar con Claude** no lo encuentra; el resto del widget funciona igual.
2. Para las barras de 5 h y semanal, dentro de Claude Code:
   ```text
   /plugin marketplace add midudev/better-claude
   /plugin install sub-meter@better-claude
   ```
   Reinicia Claude Code y envía un mensaje. A partir de esa respuesta el plugin guarda la lectura en `%USERPROFILE%\.claude\plugins\store\sub-meter_*.json`, que es lo que lee el widget.

Instalar better-claude antes o después de los widgets da igual: el widget comprueba el fichero en cada refresco.

## Instalación en otra máquina

1. Descarga el `.zip` de la [última versión](https://github.com/agenciaRSE/deskwidgets/releases/latest) y descomprímelo, o clona el repo:
   ```powershell
   git clone https://github.com/agenciaRSE/deskwidgets.git
   cd deskwidgets
   ```
2. Ejecuta el instalador por usuario (no requiere administrador):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```
   Compila `DeskWidgets.dll`, lo copia a `%LOCALAPPDATA%\Programs\DeskWidgets`, crea el acceso directo del menú Inicio, lo activa al iniciar Windows y lo abre.

Para desinstalar (quita autoarranque, acceso directo y archivos; conserva los ajustes):
```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall
```

### Probar sin instalar

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1                 # compila DeskWidgets.dll
powershell -Sta -ExecutionPolicy Bypass -File .\DeskWidgets.ps1      # lo ejecuta
```

## Actualizaciones automáticas

Haz clic derecho en cualquier widget o en el icono de la bandeja y marca **Actualizar automáticamente**. Vuelve a pulsar para desactivarlo. La opción viene desactivada y se recuerda por usuario. También se puede activar al instalar con el parámetro -AutoUpdate.

Con DeskWidgets abierto, la primera comprobación llega a los 30 segundos y se repite cada hora. Solo se instalan versiones estables más recientes de [GitHub](https://github.com/agenciaRSE/deskwidgets/releases/latest). Al activarlo autorizas la descarga y ejecución de código publicado por este repositorio. DeskWidgets comprueba el tamaño, SHA-256, nombre y versión de la DLL. Los widgets se reinician conservando sus ajustes. Si el proceso nuevo falla durante el primer minuto, el supervisor intenta restaurar la versión anterior y omite la fallida. Los errores se guardan en %APPDATA%\DeskWidgets\error.log.

Quienes tengan una versión anterior a 1.2.0 deben instalar esta versión una vez desde el ZIP del código fuente. La opción solo está disponible en instalaciones con install.ps1.

## Smart App Control

Smart App Control (Windows 11) bloquea los ejecutables sin firmar, **aunque los hayas compilado tú**. Por eso la app no es un `.exe`: se compila como `DeskWidgets.dll` y la abre `DeskWidgets.ps1`, que carga el ensamblado en memoria dentro de `powershell.exe` (firmado por Microsoft).

- No hay que desactivar Smart App Control (en Windows 11 es irreversible).
- No es una vía aprobada por SAC. Si una actualización de Windows cerrara este hueco, la alternativa limpia es firmar el binario con un certificado de confianza pública (p. ej. Azure Artifact Signing) y arrancarlo como `.exe`.

## Uso

- Arrastra un widget para moverlo. La posición se guarda en `%APPDATA%\DeskWidgets\settings.ini`.
- Pulsa **[Ordenar](#ordenar-widgets)** en **Sistema** para elegir la pantalla, la separación y la posición de los widgets visibles.
- La chincheta de la esquina superior derecha fija ese widget por encima de cualquier ventana, para seguirlo mientras trabajas; otro clic lo devuelve al escritorio. Se recuerda por widget.
  - Si Windows u otra app deja un widget fijado por detrás de ventanas normales, vuelve solo al frente sin quitarte el foco. Lo comprueba al cambiar de ventana, cuando algo cambia su orden y cada segundo. Si algo lo baja una y otra vez, pasa a intentarlo cada 30 s. No compite con otras ventanas que también estén «siempre encima».
  - Cada caso queda en `%APPDATA%\DeskWidgets\pin.log` (máx. unos 2 × 256 KB): qué falló, qué lo tapaba, la app activa y la anterior, el último cambio de orden y el último evento del sistema (suspensión, bloqueo, pantallas, Explorer). Al soltar la chincheta también se anota qué tapaba el widget. Windows no dice qué proceso cambió el orden, solo si vino de fuera. Guarda nombres de procesos y clases de ventana, nunca títulos.
- Clic derecho en un widget, o en el icono de la bandeja, para mostrar u ocultar cada widget, fijarlos todos encima, iniciar con Windows o salir.
- En **Sistema → Widgets visibles**, pulsa Red, CPU, Codex, Claude o Memoria para mostrar u ocultar el panel. El indicador azul señala los visibles. DeskWidgets recuerda la selección al reiniciar.
- En **CPU** y **Sistema**, **Cerrar** pide confirmación y solicita el cierre normal de las ventanas de la aplicación en tu sesión. No fuerza el cierre. Los procesos protegidos o sin ventana se muestran sin botón.
- **Widget de memoria**: cada fila tiene su botón y todos piden confirmación.
  - **Sesión de Claude Code**: cierra Claude y sus procesos (MCP, shells). Solo se puede si está inactiva; si está trabajando o esperando tu respuesta sale «en uso». Al cerrarla copia al portapapeles `cd "<proyecto>"; claude --resume <id>` para seguir la conversación. Las inactivas desde hace 30 min o más salen en ámbar.
  - **Navegador de pruebas**: el Chrome que abre `agent-browser`, con la web que tenía abierta.
  - **MCP huérfanos**: servidores MCP (`node`) cuyo proceso padre ya no existe. Los que tiene abiertos una app viva (Warp, VS Code, Raycast…) no salen aquí.
  - **Pestañas de Chrome**: al pulsar en la fila de Chrome se despliega un proceso por fila, con la pestaña, app, marco o extensión que lleva dentro («+N» si comparte proceso con más), su memoria y un botón **Cerrar**. La lista se desplaza con la rueda del ratón. Windows no sabe qué pestaña va en cada proceso; Chrome sí, en su administrador de tareas (`Shift+Esc`): si no está abierto, el widget lo abre un momento, lo lee y lo vuelve a cerrar. «Actualizar» lo vuelve a leer. Cerrar equivale a «Finalizar proceso» de ese administrador: la pestaña sigue abierta con el aviso «¡Vaya!» y vuelve a cargarse al recargarla.
  - **Cerrar una app** pide a sus ventanas que se cierren (Chrome guarda las pestañas) y termina lo que quede. Si es el terminal donde corren sesiones de Claude Code, el aviso lo dice.
  - **Pausar kDrive** lo cierra (libera su RAM) y lo vuelve a abrir solo a la hora indicada. La hora se guarda en `settings.ini`: si los widgets se reinician, la pausa sigue; si los cierras con «Salir», kDrive se reabre antes. Si lo abres tú antes, la pausa se olvida.
  - **Extensiones**: muestra cuántas extensiones hay activas en el perfil principal y cuánta RAM gastan sus procesos. La primera vez sale «Configurar»: en `chrome://extensions/shortcuts`, en «Disable All Extensions» › «Activar la extensión», pon `Ctrl+Shift+8` (el ámbito «En Chrome» vale: Chrome no permite «Global» para esta acción). Después, el botón trae un momento al frente una ventana de tu Chrome y pulsa el atajo. Comprueba en el almacenamiento de la extensión que ha cambiado, y si no, prueba con otra ventana (por si era de un perfil sin la extensión). Luego te devuelve a la app en la que estabas. La extensión apaga todas las que no estén en su lista blanca, o vuelve a encenderlas.
- **Liberar memoria…** (botón del widget de memoria o menú de la bandeja): panel con un escaneo nuevo en dos bloques.
  - **Recomendado · sin riesgo**, ya marcado: MCP huérfanos, navegadores de pruebas y sesiones de Claude Code inactivas desde hace 30 min o más.
  - **Más opciones**, sin marcar, de menos a más intrusivo: sesiones recientes, pausar kDrive 1 h, apagar las extensiones de Chrome y cerrar apps. No ofrece el terminal donde corren sesiones de Claude Code.
  - El botón muestra lo que vas a liberar. Al terminar enseña la RAM antes y después, copia los comandos para reanudar las sesiones cerradas y dice a qué hora vuelve kDrive.
- **Aviso de memoria**: si la RAM se queda al 85 % o más durante 30 s, sale un globo en la bandeja con lo que más ocupa y lo que se puede liberar sin riesgo. Al pulsarlo se abre el panel. No se repite hasta que la RAM baje del 80 %, y como mucho uno cada 20 min. Se desactiva en el menú: «Avisar si la memoria pasa del 85 %».
- **Analizar con Claude** (widget de sistema o menú): envía a Claude el estado del PC, los procesos que más gastan y la red con los dispositivos de la LAN, y devuelve un diagnóstico con acciones (cerrar procesos, bloquear un dispositivo en el router), en el idioma de los widgets. Usa tu suscripción vía Claude Code en modo headless (`claude -p`), sin API key.

## Cómo funciona

Todo se lee con APIs nativas, sin lanzar `netsh`, `typeperf` ni WMI:

| Dato | Fuente |
|---|---|
| Wi-Fi | `wlanapi.dll` (`WlanQueryInterface`) |
| Tráfico | diferencias de `NetworkInterface.GetIPStatistics()` |
| Dispositivos | barrido de ping del /24 cada 3 min y después la tabla ARP (`GetIpNetTable`) |
| CPU, GPU, disco | PDH con rutas de contador en inglés (`PdhAddEnglishCounter`), así funciona con Windows en cualquier idioma |
| RAM, tiempo encendido | `GlobalMemoryStatusEx`, `GetTickCount64` |
| Consumo de Claude | transcripts `~/.claude/projects/**/*.jsonl`, leídos de forma incremental (solo los bytes nuevos de cada fichero) |
| Límites 5 h / semanal | plugin `sub-meter` de better-claude (`~/.claude/plugins/store/sub-meter_*.json`: `percentUsed` + `resetsAt`) |
| Procesos y memoria (widget de memoria) | `NtQuerySystemInformation(SystemProcessInformation)`: todos los procesos con padre, fecha de creación y **conjunto de trabajo privado** (la columna «Memoria» del Administrador de tareas) en una sola llamada. Cada 3 s, ~6 ms |
| Línea de comandos | `NtQueryInformationProcess` (clase 60), solo de chrome, claude, node y kDrive, en caché por PID + fecha de creación |
| Pestañas de cada proceso de Chrome | UI Automation sobre el administrador de tareas de Chrome (pestaña «Pestañas y extensiones»): cada fila da la tarea y el PID; las filas sin PID son del proceso de arriba. Reconoce Chrome en español, inglés y catalán |
| Estado de las extensiones | `Secure Preferences` (activas), `Preferences` (atajo) y el log LevelDB de `chrome.storage.sync` de la extensión (`isDisablingOtherExts`) |

El coste del widget de Claude es **equivalente a precios de la API** (entrada/salida/caché por familia de modelo), no lo que pagas con la suscripción; sirve para ver el valor real del uso.

## Límites

- Sin temperaturas: Windows solo las expone a procesos con permisos de administrador o a drivers del fabricante.
- En modo escritorio, Win+D oculta los widgets como cualquier otra ventana.
- El escaneo de dispositivos solo cubre el /24 de tu IP; los que no responden a ARP no aparecen.
- No hay ancho de banda por proceso (requiere ETW): «Apps que más consumen» ordena por RAM/CPU.
- El widget de memoria no «limpia» la RAM vaciando working sets ni la lista standby: es cosmético (Windows la vuelve a llenar) y lo segundo exige administrador. Libera memoria cerrando cosas.
- Chrome no dice desde fuera qué pestaña va en cada proceso (la línea de comandos no lleva la URL, `chrome.processes` solo existe en Dev/Canary y el puerto de depuración está bloqueado en el perfil normal): se lee de su administrador de tareas, que necesita la columna «ID de proceso» (viene activada). Una actualización de Chrome que cambie esa ventana puede romper la lectura; entonces sale el motivo y «Reintentar». Tampoco deja desactivar extensiones desde fuera: por eso se usa Disable All Extensions. Solo actúa sobre el perfil principal (`Default`).
- En Memoria o en el análisis de Claude se puede forzar el cierre de un proceso; para cerrar una sesión de Claude Code eso no pierde nada (el historial ya está guardado), pero sí lo que una app no haya guardado si no responde al cierre normal.
- Las barras de 5 h y semanal solo se refrescan mientras Claude Code está en ejecución (es quien actualiza el fichero de `sub-meter`).
- Si un cuelgue deja ese fichero lleno de bytes nulos, sub-meter ya no lo reescribe. El widget lo detecta, lo mueve a `%TEMP%\sub-meter_*.corrupt.json` y muestra «regenerando…» hasta que sub-meter crea uno nuevo (segundos, con Claude Code abierto).

## Estructura

```
build.ps1          Compila src\*.cs → DeskWidgets.dll (csc.exe de .NET Framework 4.8)
DeskWidgets.ps1    Lanzador: carga el .dll en memoria dentro de powershell.exe
install.ps1        Instala/desinstala por usuario (-Uninstall)
src\Lang.cs        Idioma: L.T("English", "Español"), porcentajes y horas
src\Widget.cs      Base: ventana sin borde, DPI-aware, helpers de dibujo, botones/zonas
src\PinGuard.cs    Vigila los widgets fijados: detecta si quedan detrás y registra el contexto
src\NetWidget.cs   Widget de conexión
src\CpuWidget.cs    CPU, carga por procesador y procesos
src\PcWidget.cs    Widget de sistema (+ cerrar apps, + botón de análisis)
src\CodexWidget.cs  Panel de Codex y robot interactivo
src\CodexUsage.cs   Lectura incremental de sesiones JSONL
src\Updates.cs      Actualizaciones automáticas opcionales
src\ClaudeWidget.cs Widget de consumo de Claude
src\MemWidget.cs   Widget de memoria (+ pausa de kDrive, + extensiones de Chrome)
src\ChromeTabs.cs  Lee el administrador de tareas de Chrome (pestañas de cada proceso)
src\MemScan.cs     Lista de procesos, agrupación por app/sesión y cierre de grupos
src\FreePanel.cs   Panel «Liberar memoria» (sugerencias, progreso, resultado)
src\Advisor.cs     Análisis con Claude (prompt, esquema JSON, cierre de procesos)
src\Native.cs      P/Invoke (WlanAPI, PDH, ARP, memoria, DWM)
src\Program.cs     Arranque, bandeja, menú, un único proceso
docs\*.png         Capturas del README (inglés y español)
```

## Licencia

[MIT](LICENSE). El plugin `sub-meter` es de [better-claude](https://github.com/midudev/better-claude) (MIT, midudev) y no se incluye aquí.
