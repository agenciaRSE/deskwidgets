# Hoy · Today

[English](#today) · [Volver a DeskWidgets](../README.es.md)

## Hoy

Abre **Hoy** con un clic en el icono de DeskWidgets en la bandeja, desde **Sistema** o con **Ctrl + Alt + W** cuando el atajo esté libre. Al instalar desde el código fuente también tendrás un acceso directo en Inicio. El panel se abre en el monitor del puntero y se cierra al cambiar de ventana. La chincheta lo mantiene a la vista. Los seis widgets del escritorio conservan su distribución.

### Botón de la barra de tareas

Haz clic derecho en el icono de la bandeja y marca **Botón Hoy en la barra de tareas**. También puedes pasar `-TodayButton` al instalador. Pulsa **Hoy** para abrir y cerrar el panel. Si tienes varios monitores, pulsar el botón de otro monitor lleva el panel allí. Para ocultar el botón, desmarca la misma opción en el menú.

![Botón Hoy con datos de ejemplo](today-button.png)

Es una pequeña ventana de DeskWidgets sobre el margen izquierdo libre de una barra centrada. No modifica el Explorador ni las aplicaciones ancladas. Se aparta si el botón de Widgets de Windows está activo, si se oculta la barra o si no hay espacio. El número de correos se oculta si falta alguna lectura o si has silenciado el correo. Las sesiones en espera tienen prioridad sobre las que están en curso.

| Acción | Cómo hacerlo |
| --- | --- |
| Actualizar | Pulsa **F5** o el botón de la flecha circular. |
| Limpiar Gmail | Pulsa **Limpiar** en la tarjeta Correo. Solo aparece si hay una cuenta de Gmail y existe tu script en `~/.claude/skills/limpiar-bandeja/scripts/limpiar.ps1`. Hoy lo ejecuta con `-Json` y espera una línea `{"estado":"lanzada","mensaje":"…"}`. También acepta los estados `en_marcha` y `error`. |
| Ver las sesiones en curso | Pulsa el contador de sesiones activas. Púlsalo otra vez para ver las demás. |
| Volver a una sesión | En Codex, pulsa la fila para abrir el hilo si tienes la aplicación registrada. En Claude, la fila copia el ID de la sesión. |
| Leer más | Usa las flechas de cada sección o gira la rueda del ratón sobre ella. |
| Guardar noticias | Pulsa el marcador del titular. **Guardados** o **Ctrl + S** abre la colección local, de hasta 100 enlaces. |
| Consultar las fuentes | **Fuentes** muestra la última lectura de cada canal. Si falla alguno, conserva los titulares válidos de la última consulta. |
| Ajustar avisos | El botón de ajustes permite silenciar por separado el correo y las sesiones, pausar las noticias o mantener abierto el panel. |
| Cerrar | **Esc** vuelve de una vista secundaria o cierra el panel. |

**Sesiones.** Al abrir Hoy por primera vez, DeskWidgets comprueba los estados locales de Codex y Claude Code sin anunciar el historial. Después consulta los cambios aproximadamente cada cinco segundos. Cada aviso indica el agente, el nombre de la sesión o un identificador breve y el resultado. Si coinciden varios, se muestran en orden, separados por nueve segundos. Los avisos pendientes esperan a que desbloquees el escritorio. Windows puede conservarlos en su centro de notificaciones o silenciarlos con No molestar. El correo sigue ocultando los asuntos.

**Integración con Nexo 0.4 o posterior.** Con los avisos de sesiones activados, Hoy recibe los finales de turno de la terminal, el asistente y Comparar mediante mensajes locales de Windows. Los avisos indican el nombre de sesión, el número de consulta o la letra A–D y el especialista. Un reintento conserva la letra original. Este intercambio excluye las preguntas, respuestas y órdenes. Al pulsar un aviso se abre Hoy. Desactiva los avisos en Preferencias para cerrar el receptor, descartar la cola y detener las consultas de esa sección mientras el panel esté cerrado.

Codex muestra los eventos recientes de las últimas 24 horas, con un máximo de 100 registros de sesión. El título procede de `session_index.jsonl`. El estado depende de los eventos que publique el cliente. Tras veinte minutos sin señales, una sesión en curso pasa a «Sin actividad». Claude muestra sesiones locales con un proceso activo y un archivo de estado en `~/.claude/sessions`. Solo se puede mostrar «Te espera» cuando el cliente expone ese estado. Un cambio de formato del cliente puede afectar a las lecturas.

**Noticias.** Al abrir el panel se recupera la última edición local. Cada 30 minutos, mientras esté visible, se consultan canales RSS y Atom por HTTPS. **Todo** reserva el primer puesto de cada tema para una noticia reciente y después ordena por fecha. La sección **GEO** agrupa noticias sobre visibilidad en buscadores y respuestas de IA mediante palabras clave. Los titulares mantienen el idioma de la fuente y caducan a los 21 días. Los marcadores se conservan hasta que los quites. Show HN abre el debate del proyecto. Ninguna noticia genera un aviso de Windows.

### Correo en este equipo

Cada perfil de Windows empieza sin cuentas. Pulsa **Configurar correo** o ve a **Preferencias → Mis cuentas → Añadir cuenta**. Elige Gmail o IMAP, indica el nombre y la dirección que utilizas y guarda. Para editar una cuenta, pulsa su fila. **Quitar** pide una segunda pulsación y solo retira la cuenta del panel. Puedes añadir hasta cuatro buzones.

La configuración se guarda en `%LOCALAPPDATA%\DeskWidgets\Today\accounts.json` y se conserva al actualizar. Si prefieres editar el archivo a mano, cierra DeskWidgets antes y ábrelo de nuevo al terminar. Este ejemplo usa direcciones ficticias.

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
- Mantén las contraseñas en el almacén que usa el conector. No las incluyas en el JSON. Las direcciones y rutas quedan en el equipo. DeskWidgets mantiene las cabeceras de correo y los títulos de sesión en memoria. Los títulos también pueden aparecer en los avisos de Windows. Solo los titulares públicos, enlaces y fechas se guardan en `feeds.json` y `saved.json`. No compartas tu carpeta de configuración.
- El botón **Hoy** de Sistema suma los no leídos cuando todas las cuentas ofrecen una lectura y los avisos de correo están activos. Si una cuenta falla se oculta el total. El panel muestra el estado de cada una.

### Mis temas y mis fuentes

![Selector de temas](today-settings-es.png)

En **Preferencias → Mis temas** hay seis temas iniciales que comparten las instalaciones nuevas. Desmarca los que no te interesen. Las fuentes de esos temas dejan de consultarse y desaparecen sus pestañas. Los artículos que hayas guardado siguen en **Guardados**.

En **Mis fuentes RSS → Añadir fuente**, escribe un nombre y la dirección HTTPS directa de un canal público RSS o Atom. Puedes añadir hasta ocho y desmarcar los seis temas iniciales para leer solo tus fuentes. Abre **Mis RSS** para verlas juntas. Pulsa una fila de la configuración para editarla o quitarla. Evita las direcciones con contraseña, claves o enlaces privados. El lector no sigue redirecciones.

Las preferencias se guardan en `interests.json` junto a las cuentas. Cada perfil de Windows conserva su propia configuración. Quienes compartan el mismo usuario de Windows comparten también esta configuración y las sesiones locales. Al copiar el código o actualizar la aplicación, las cuentas y las preferencias personales se quedan en su carpeta original.

### Widgets de Windows

El instalador conserva la opción de Widgets de Windows. Puedes ocultarla o recuperarla en **Configuración → Personalización → Barra de tareas → Widgets**. [Microsoft explica el acceso al panel original con Win + W](https://support.microsoft.com/es-es/windows/experience/personalization/stay-up-to-date-with-widgets-in-windows). El [proveedor experimental](windows.md#español) está desactivado por defecto.

## Today

Click the tray icon once, choose **Today** in System or use **Ctrl + Alt + W** if available. A source install also adds a Start menu shortcut. The board opens on the pointer's display. Pin it to keep it visible when switching apps. Use **Esc** to go back or close it. The six desktop widgets keep their current layout.

Right-click the tray icon and enable **Today button on the taskbar**, or pass `-TodayButton` to the installer. Click the button to toggle Today on that screen. Click it on another display to move the panel there. Clear the same menu option to hide it.

The button is a small DeskWidgets window in the empty left margin of a centered taskbar. It leaves Explorer and the pinned apps alone. It yields to Microsoft Widgets, hidden taskbars and other controls using the space. Waiting sessions take precedence over running sessions.

- **Mail** and **session** alerts start after the first opening. The initial reading is silent. Mail subjects stay hidden. Each session alert shows its agent, title or short identifier and result. Simultaneous alerts appear separately, nine seconds apart. Pending alerts wait until the desktop is unlocked. Windows may retain notifications in Notification Center or suppress them under Do Not Disturb. Disable either alert in Preferences to stop background checks for that section while the board is closed.
- **Nexo 0.4 and later** sends local Windows messages to Today when a terminal turn, assistant request or comparison session ends. The alert identifies the session, request number or comparison letter A–D and role. Retries keep the original letter. Requests, answers and commands stay out of these messages. Clicking an alert opens Today. Muting session alerts closes the receiver and clears the queue.
- **Sessions** checks local status about every five seconds. Filter with the active count. Codex uses recent rollout event headers and `session_index.jsonl` for up to 100 sessions over 24 hours. An active session with no signal for 20 minutes is marked inactive. Click to open its thread through the registered Codex app. Claude Code uses `~/.claude/sessions` and verifies that the process is still alive. Click to copy its session ID. Attention alerts depend on the states each client exposes.
- **News** refreshes public HTTPS feeds every 30 minutes while open. Titles retain the source language. **All** presents one recent story per subject first. **GEO** matches titles about visibility in AI search. Items expire after 21 days. **Sources** shows refresh and cache status. Show HN opens the discussion. Use **F5** to refresh, the wheel or arrow buttons to page, and bookmarks or **Ctrl + S** to revisit up to 100 saved stories. News never triggers notifications.
- **Windows** keeps its own Widgets setting. To hide or restore the original button, use Settings → Personalization → Taskbar → Widgets.

### Email setup

Each Windows profile starts with no inboxes. Select **Set up mail** or **Preferences → My accounts → Add account**. Pick Gmail or IMAP, enter a label and address, and save. Select an existing row to edit it or press **Remove** twice to forget it in Today. You can have up to four inboxes. Today saves these settings in `%LOCALAPPDATA%\DeskWidgets\Today\accounts.json`. If you prefer editing the file directly, close DeskWidgets first and follow the [example above](#correo-en-este-equipo).

**Gmail** reads the unread count from the open Inbox tab via Windows accessibility every 45 seconds. Supported browsers are Chrome, Edge, Brave, Vivaldi and Firefox. The tab title must include the exact account and a recognized English, Spanish or Catalan inbox label. A dash means no reading. Gmail may count conversations. Alerts reflect a net increase. The board opens the inbox without accessing cookies, subjects or bodies.

**IMAP** requires an existing [imap-email-mcp](https://github.com/agenciaRSE/imap-email-mcp) setup. Supply trusted absolute local paths to Python and the connector. Keep the password in the connector's credential store. The optional server defaults to `mail.<domain>`. DeskWidgets calls `search_emails` every two minutes for up to 100 unread headers in INBOX, preserving read flags. Click a populated row for headers. The arrow opens the optional HTTPS webmail address or Outlook via `ms-outlook`.

The System button shows the combined unread badge while mail alerts are enabled and all accounts have valid readings. Addresses and paths stay in the local accounts file. DeskWidgets keeps headers and session names in memory. Session names may also appear in Windows notifications. Public headlines and bookmarks use `feeds.json` and `saved.json` in the same local folder.

### Interests and feeds

![Choose topics](today-settings-en.png)

Use **Preferences → Interests** to turn off any of the six initial topics. Today skips their sources and hides their tabs. Saved articles remain available. **My RSS feeds → Add feed** accepts a label and the direct HTTPS address of a public RSS or Atom feed. Avoid passwords, tokens and private links. The reader does not follow redirects. Add up to eight feeds, select **My feeds** to read them together, or select a row in settings to edit or remove it. You can turn off all six initial topics and read only your own feeds.

Your choices are stored in `interests.json` next to the accounts file. People sharing the same Windows sign-in share these settings and local sessions. Installing on another PC or downloading the source does not transfer your accounts or interests. The [experimental Windows provider](windows.md#english) is disabled by default.
