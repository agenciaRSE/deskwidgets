# Hoy · Today

[English](#today) · [Volver a DeskWidgets](../README.es.md)

## Hoy

Abre **Hoy** con un clic en el icono de DeskWidgets en la bandeja, desde **Sistema** o con **Ctrl + Alt + W** cuando el atajo esté libre. Al instalar desde el código fuente también tendrás un acceso directo en Inicio. El panel se abre en el monitor del puntero y se cierra al cambiar de ventana. La chincheta lo mantiene a la vista. Los seis widgets del escritorio conservan su distribución.

| Acción | Cómo hacerlo |
| --- | --- |
| Actualizar | Pulsa **F5** o el botón de la flecha circular. |
| Ver las sesiones en curso | Pulsa el contador de sesiones activas. Púlsalo otra vez para ver las demás. |
| Volver a una sesión | En Codex, pulsa la fila para abrir el hilo si tienes la aplicación registrada. En Claude, la fila copia el ID de la sesión. |
| Leer más | Usa las flechas de cada sección o gira la rueda del ratón sobre ella. |
| Guardar noticias | Pulsa el marcador del titular. **Guardados** o **Ctrl + S** abre la colección local, de hasta 100 enlaces. |
| Consultar las fuentes | **Fuentes** muestra la última lectura de cada canal. Si falla alguno, conserva los titulares válidos de la última consulta. |
| Ajustar avisos | El botón de ajustes permite silenciar por separado el correo y las sesiones, pausar las noticias o mantener abierto el panel. |
| Cerrar | **Esc** vuelve de una vista secundaria o cierra el panel. |

**Sesiones.** Desde la primera apertura, DeskWidgets comprueba aproximadamente cada diez segundos los estados locales de Codex y Claude Code. La primera lectura no genera avisos. Windows puede silenciarlos en el modo No molestar. Los avisos omiten títulos y asuntos. Si desactivas los avisos de una sección, deja de consultarla mientras el panel está cerrado.

Codex muestra los eventos recientes de las últimas 24 horas, con un máximo de 100 registros de sesión. El título procede de `session_index.jsonl`. El estado depende de los eventos que publique el cliente. Tras veinte minutos sin señales, una sesión en curso pasa a «Sin actividad». Claude muestra sesiones locales con un proceso activo y un archivo de estado en `~/.claude/sessions`. Solo se puede mostrar «Te espera» cuando el cliente expone ese estado. Un cambio de formato del cliente puede afectar a las lecturas.

**Noticias.** Al abrir el panel se recupera la última edición local. Cada 30 minutos, mientras esté visible, se consultan canales RSS y Atom por HTTPS. **Todo** reserva el primer puesto de cada tema para una noticia reciente y después ordena por fecha. La sección **GEO** agrupa noticias sobre visibilidad en buscadores y respuestas de IA mediante palabras clave. Los titulares mantienen el idioma de la fuente y caducan a los 21 días. Los marcadores se conservan hasta que los quites. Show HN abre el debate del proyecto. Ninguna noticia genera un aviso de Windows.

### Correo en este equipo

El correo es opcional. Para usarlo, cierra DeskWidgets y guarda un archivo JSON en `%LOCALAPPDATA%\DeskWidgets\Today\accounts.json`. Usa hasta cuatro cuentas. Sustituye las direcciones y rutas de ejemplo por las tuyas y vuelve a abrir DeskWidgets.

```json
[
  {
    "Name": "Estudio Norte",
    "Type": "gmail",
    "Address": "equipo@example.org"
  },
  {
    "Name": "Agencia Sur",
    "Type": "imap",
    "Address": "info@example.net",
    "Python": "C:/ruta/de/python.exe",
    "Connector": "C:/ruta/de/imap_mcp.py",
    "Server": "mail.example.net",
    "Webmail": "https://mail.example.net/"
  }
]
```

- **Gmail** consulta cada 45 segundos el contador de la pestaña **Recibidos** mediante Accesibilidad de Windows. Déjala abierta en Chrome, Edge, Brave, Vivaldi o Firefox. El título debe identificar la cuenta exacta y la bandeja en español, inglés o catalán. Esta lectura depende del navegador y del formato del título. Si la pestaña no está disponible aparece una raya. El contador puede agrupar conversaciones. El aviso se basa en el aumento neto entre dos lecturas. El panel abre la bandeja y no accede a cookies, cuerpos ni asuntos.
- **IMAP** requiere [imap-email-mcp](https://github.com/agenciaRSE/imap-email-mcp) configurado para esa cuenta. Usa rutas absolutas locales de confianza. DeskWidgets llama a `search_emails` cada dos minutos, solo en INBOX y para mensajes sin leer. Muestra hasta 100 cabeceras, con «100+» al llegar al límite. Los mensajes conservan su estado. Pulsa una cuenta con mensajes para consultar los remitentes y asuntos. La flecha abre la bandeja. Si omites `Webmail`, se abre Outlook mediante el protocolo `ms-outlook`. `Server` también es opcional si el servidor es `mail.<dominio>`.
- Mantén las contraseñas en el almacén que usa el conector. No las incluyas en el JSON. Las direcciones y rutas quedan en el equipo. Las cabeceras de correo y los títulos de sesión permanecen en memoria. Solo los titulares públicos, enlaces y fechas se guardan en `feeds.json` y `saved.json`. No compartas tu carpeta de configuración.
- El botón **Hoy** de Sistema suma los no leídos cuando todas las cuentas ofrecen una lectura y los avisos de correo están activos. Si una cuenta falla se oculta el total. El panel muestra el estado de cada una.

**Windows.** El instalador conserva la opción de Widgets de Windows. Puedes ocultarla o recuperarla en **Configuración → Personalización → Barra de tareas → Widgets**. [Microsoft explica el acceso al panel original con Win + W](https://support.microsoft.com/es-es/windows/experience/personalization/stay-up-to-date-with-widgets-in-windows).

## Today

Click the tray icon once, choose **Today** in System or use **Ctrl + Alt + W** if available. A source install also adds a Start menu shortcut. The board opens on the pointer's display. Pin it to keep it visible when switching apps. Use **Esc** to go back or close it. The six desktop widgets keep their current layout.

- **Mail** and **session** alerts start after the first opening. The initial reading is silent. Notifications omit message subjects and session titles. Windows Do Not Disturb may suppress them. Disable either alert in Preferences to stop background checks for that section while the board is closed.
- **Sessions** checks local status about every ten seconds. Filter with the active count. Codex uses recent rollout event headers and `session_index.jsonl` for up to 100 sessions over 24 hours. An active session with no signal for 20 minutes is marked inactive. Click to open its thread through the registered Codex app. Claude Code uses `~/.claude/sessions` and verifies that the process is still alive. Click to copy its session ID. Attention alerts depend on the states each client exposes.
- **News** refreshes public HTTPS feeds every 30 minutes while open. Titles retain the source language. **All** presents one recent story per subject first. **GEO** matches titles about visibility in AI search. Items expire after 21 days. **Sources** shows refresh and cache status. Show HN opens the discussion. Use **F5** to refresh, the wheel or arrow buttons to page, and bookmarks or **Ctrl + S** to revisit up to 100 saved stories. News never triggers notifications.
- **Windows** keeps its own Widgets setting. To hide or restore the original button, use Settings → Personalization → Taskbar → Widgets.

### Email setup

Close DeskWidgets. Save up to four entries in `%LOCALAPPDATA%\DeskWidgets\Today\accounts.json` using the [example above](#correo-en-este-equipo). Restart DeskWidgets.

**Gmail** reads the unread count from the open Inbox tab via Windows accessibility every 45 seconds. Supported browsers are Chrome, Edge, Brave, Vivaldi and Firefox. The tab title must include the exact account and a recognized English, Spanish or Catalan inbox label. A dash means no reading. Gmail may count conversations. Alerts reflect a net increase. The board opens the inbox without accessing cookies, subjects or bodies.

**IMAP** requires an existing [imap-email-mcp](https://github.com/agenciaRSE/imap-email-mcp) setup. Supply trusted absolute local paths to Python and the connector. Keep the password in the connector's credential store. The optional server defaults to `mail.<domain>`. DeskWidgets calls `search_emails` every two minutes for up to 100 unread headers in INBOX, preserving read flags. Click a populated row for headers. The arrow opens the optional HTTPS webmail address or Outlook via `ms-outlook`.

The System button shows the combined unread badge while mail alerts are enabled and all accounts have valid readings. Addresses and paths stay in the local accounts file. Headers and session names remain in memory. Public headlines and bookmarks use `feeds.json` and `saved.json` in the same local folder.
