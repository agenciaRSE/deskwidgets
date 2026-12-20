using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using C = TodaySurface;

sealed partial class TodayPanel
{
    void Configure(Page page)
    {
        configuring = true;
        sources = false;
        preferences = page;
        channelOffset = 0;
        Redraw();
    }

    void GoBack()
    {
        if (configuring && preferences != Page.Preferences)
        {
            Configure(preferences == Page.Channels ? Page.Interests : Page.Preferences);
            return;
        }
        configuring = sources = false;
        Redraw();
    }

    void SettingsButton(C c, string id, string label, int x, int y, int w, Action click)
    {
        c.Box(x, y, w, 36, C.Soft, 8);
        c.Text(label, x + 3, y, w - 6, 36, 13, C.Blue, true, 1);
        Hit(id, label, x, y, w, 36, click);
    }

    void EditRow(C c, int i, Rectangle row, string name, string detail, Color color, Action run)
    {
        c.Rule(row.X + 16, row.Top, row.Width - 32);
        c.Dot(row.X + 22, row.Top + row.Height / 2, 4, color);
        int start = row.X + 37, w = row.Width - 84;
        c.Text(name, start, row.Top + row.Height / 2 - 22, w, 23, 14, C.White, true);
        c.Text(detail, start, row.Top + row.Height / 2, w, 21, 12, C.Muted);
        c.Icon("next", row.Right - 35, row.Top + row.Height / 2 - 9, 18, C.Blue);
        Hit("edit-" + i, L.T("Edit ", "Editar ") + name + "\n" + detail, row.X + 9, row.Top + 1, row.Width - 18, row.Height - 2, run);
    }

    void Accounts(C c, Rectangle r)
    {
        Card(c, r, "mail", L.T("My accounts", "Mis cuentas"), C.Blue, 90);
        ReturnButton(c, r);
        int count = data.Mail.Length;
        int step = Math.Min(74, (r.Height - 108) / Math.Max(1, count));
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var account = data.Mail[i].Account;
            bool gmail = account.Type == "gmail";
            EditRow(c, i, new Rectangle(r.Left, r.Top + 52 + i * step, r.Width, step), account.Name,
                (gmail ? "Gmail" : "IMAP") + "  ·  " + account.Address, gmail ? C.Pink : C.Blue, () => EditAccount(index));
        }
        int end = r.Top + 54 + step * count;
        if (r.Bottom - end > 155)
        {
            string note = data.InvalidAccounts ? L.T("Check accounts.json. Your file has been preserved.", "Revisa accounts.json. Se ha conservado tu archivo.") :
                L.T("Add up to four inboxes on this PC. Gmail reads the Inbox tab. IMAP uses your existing local connector.",
                    "Añade hasta cuatro cuentas en este PC. Gmail lee la pestaña Recibidos. IMAP usa tu conector local.");
            c.Text(note, r.X + 18, end + 12, r.Width - 36, 92, 14, data.InvalidAccounts ? C.Gold : C.Muted, false, 0, true);
        }
        int w = (r.Width - 42) / 2;
        SettingsButton(c, "guide", L.T("Setup guide", "Ver guía"), r.Left + 16, r.Bottom - 50, w, MailHelp);
        if (!data.InvalidAccounts && count < 4)
            SettingsButton(c, "add-account", L.T("Add account", "Añadir cuenta"), r.Right - w - 16, r.Bottom - 50, w, () => EditAccount(-1));
    }

    void EditAccount(int index)
    {
        var accounts = data.Mail.Select(m => m.Account).ToList();
        Editing = true;
        try
        {
            using (var form = new TodayEditor(index < 0 ? null : accounts[index], null, false, width, height))
            {
                form.Save = remove =>
                {
                    var next = accounts.ToList();
                    if (remove) next.RemoveAt(index);
                    else if (index < 0) next.Add(form.Account);
                    else next[index] = form.Account;
                    if (!Inbox.Valid(next.ToArray())) return L.T("Check the address and avoid duplicates.", "Revisa la dirección. No repitas cuentas.");
                    if (!data.SaveAccounts(next.ToArray())) return SaveError;
                    mailIndex = -1;
                    mailOffset = 0;
                    return null;
                };
                form.ShowDialog(this);
            }
        }
        finally { Editing = false; Redraw(); }
    }

    static string SaveError
    {
        get { return L.T("Could not save. Check the local file and reopen DeskWidgets.", "No se pudo guardar. Revisa el archivo local y reinicia DeskWidgets."); }
    }

    bool ApplyInterests(Interests value)
    {
        if (!data.SaveInterests(value)) return false;
        if (topic != Topic.Saved && !value.Includes(topic)) topic = Topic.All;
        sourceOffset = newsOffset = 0;
        return true;
    }

    void Topics(C c, Rectangle r)
    {
        Card(c, r, "news", L.T("Interests", "Mis temas"), C.Purple, 90);
        ReturnButton(c, r);
        if (data.InvalidInterests)
        {
            Empty(c, r, L.T("Check interests.json on this PC.", "Revisa interests.json en este equipo."));
            return;
        }
        int row = Math.Min(73, (r.Height - 112) / 3), w = (r.Width - 42) / 2;
        for (int i = 0; i < Interests.Categories.Length; i++)
        {
            Topic t = Interests.Categories[i];
            bool on = data.Choices.Includes(t);
            string label = t == Topic.Web ? L.T("Web dev", "Desarrollo web") : TodayText.Label(t);
            int x = i % 2 == 0 ? r.X + 16 : r.Right - w - 16, y = r.Y + 54 + (i / 2) * row;
            int cy = y + (row - 8) / 2;
            var color = Accent(t);
            c.Box(x, y, w, row - 8, on ? Color.FromArgb(33, color) : C.Canvas, 9);
            c.Text(label, x + 10, y, w - 36, row - 8, w < 160 ? 12 : 14, on ? C.White : C.Muted, true);
            c.Box(x + w - 25, cy - 8, 16, 16, on ? color : C.Soft, 5, !on);
            if (on)
                using (var p = new Pen(C.Canvas, 1.8f))
                    c.G.DrawLines(p, new[] { new Point(x + w - 21, cy), new Point(x + w - 18, cy + 3), new Point(x + w - 13, cy - 3) });
            Hit("interest-" + t, label + " · " + (on ? L.T("On", "Activado") : L.T("Off", "Desactivado")),
                x, y, w, row - 8, () => { if (!ApplyInterests(data.Choices.Toggle(t))) Flash(SaveError); });
        }
        int bottom = r.Y + 54 + 3 * row;
        if (r.Bottom - bottom >= 167)
        {
            c.Text(L.T("Your selection stays on this PC.", "Tu selección se guarda en este PC."), r.Left + 17, bottom + 12, r.Width - 34, 24, 14, C.White, true);
            c.Text(L.T("Only selected topics are fetched. Add your own RSS or Atom feeds for other interests.",
                "Solo se consultan los temas activos. Para otros intereses, añade tus propias fuentes RSS o Atom."),
                r.Left + 17, bottom + 40, r.Width - 34, 72, 13, C.Muted, false, 0, true);
        }
        SettingsButton(c, "channels", L.T("My RSS feeds", "Mis fuentes RSS") + "  ·  " + data.Choices.Channels.Length,
            r.Left + 16, r.Bottom - 50, r.Width - 32, () => Configure(Page.Channels));
    }

    void Channels(C c, Rectangle r)
    {
        Card(c, r, "news", L.T("My feeds", "Mis RSS"), C.Purple, 90);
        ReturnButton(c, r);
        var list = data.Choices.Channels;
        int perPage = Math.Max(1, (r.Height - 150) / 56);
        Rectangle rows = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom - 53);
        channelOffset = Pager(c, rows, "channels", list.Length, channelOffset, perPage, n => channelOffset = n, out wheelSources);
        if (list.Length == 0) Empty(c, r, L.T("Add a public RSS or Atom feed over HTTPS.",
            "Añade una fuente pública RSS o Atom por HTTPS."));
        for (int i = 0; i < perPage && channelOffset + i < list.Length; i++)
        {
            int index = channelOffset + i;
            EditRow(c, i, new Rectangle(r.Left, r.Top + 52 + i * 56, r.Width, 56), list[index].Name,
                new Uri(list[index].Url).Host, C.Purple, () => EditFeed(index));
        }
        if (list.Length < 8)
            SettingsButton(c, "add-feed", L.T("Add feed", "Añadir fuente"), r.Left + 16, r.Bottom - 50, r.Width - 32, () => EditFeed(-1));
    }

    void EditFeed(int index)
    {
        var channels = data.Choices.Channels;
        Editing = true;
        try
        {
            using (var form = new TodayEditor(null, index < 0 ? null : channels[index], true, width, height))
            {
                form.Save = remove =>
                {
                    var next = channels.ToList();
                    if (remove) next.RemoveAt(index);
                    else if (index < 0) next.Add(form.Channel);
                    else next[index] = form.Channel;
                    var value = new Interests { Selected = data.Choices.Selected, Channels = next.ToArray() };
                    if (!value.Valid()) return L.T("Each feed needs a different name and URL.", "Cada fuente necesita un nombre y una URL distintos.");
                    return ApplyInterests(value) ? null : SaveError;
                };
                form.ShowDialog(this);
            }
        }
        finally { Editing = false; Redraw(); }
    }
}
// Native text fields support the system keyboard, caret, IME and accessibility.
// There is deliberately no field for a password, token or server-side account.
sealed class TodayEditor : Form
{
    readonly bool feed, existing;
    readonly float scale;
    readonly Panel fields = new Panel { AutoScroll = true, BackColor = C.Card };
    readonly TextBox name, address, python, connector, server, webmail;
    readonly Label note, error;
    readonly Button gmail, imap, remove;
    readonly List<Control> extra = new List<Control>();
    readonly Font text, bold;
    readonly int full;
    bool useImap, confirm;
    int y, normal;
    public Func<bool, string> Save;
    public Inbox Account;
    public Interests.Channel Channel;

    internal TodayEditor(Inbox account, Interests.Channel channel, bool isFeed, int maxWidth = 480, int maxHeight = 760)
    {
        feed = isFeed;
        existing = account != null || channel != null;
        useImap = account != null && account.Type == "imap";
        Text = feed ? L.T("RSS or Atom feed", "Fuente RSS o Atom") : L.T("Email account", "Cuenta de correo");
        AccessibleName = Text;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = C.Canvas;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        TopMost = true;
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
        full = Math.Max(292, Math.Min(460, maxWidth - 24));
        int height = Math.Min(feed ? 342 : useImap ? 654 : 422, Math.Max(276, maxHeight - 80));
        ClientSize = new Size(Px(full), Px(height));
        text = new Font("Segoe UI", 13 * scale, GraphicsUnit.Pixel);
        bold = new Font("Segoe UI Semibold", 13 * scale, GraphicsUnit.Pixel);
        Font = text;
        Controls.Add(fields);
        fields.Bounds = Box(0, 0, full, height - 94);
        fields.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        int w = full - 54;
        y = 16;
        if (!feed)
        {
            gmail = ActionButton(fields, "gmail", "Gmail", 18, y, (w - 8) / 2, () => Switch(false));
            imap = ActionButton(fields, "imap", "IMAP", 24 + w / 2, y, (w - 8) / 2, () => Switch(true));
            y += 46;
        }
        name = Field("label", L.T("Display name", "Nombre para mostrar"), feed ? 36 : 32, w);
        address = Field("address", feed ? L.T("Public HTTPS URL", "URL pública HTTPS") : L.T("Email address", "Dirección de correo"), feed ? 2048 : 254, w);
        name.Text = feed ? (channel == null ? "" : channel.Name) : (account == null ? "" : account.Name);
        address.Text = feed ? (channel == null ? "" : channel.Url) : (account == null ? "" : account.Address);
        normal = y;
        if (!feed)
        {
            var basic = fields.Controls.Cast<Control>().ToArray();
            server = Field("server", L.T("IMAP server (optional)", "Servidor IMAP (opcional)"), 254, w);
            webmail = Field("webmail", L.T("Webmail URL (optional)", "URL del webmail (opcional)"), 2048, w);
            python = Field("python", L.T("Local Python executable", "Ejecutable local de Python"), 1024, w, "python.exe");
            connector = Field("connector", L.T("Local IMAP connector", "Conector IMAP local"), 1024, w, "imap_mcp.py");
            if (account != null)
            {
                python.Text = account.Python;
                connector.Text = account.Connector;
                server.Text = account.Server;
                webmail.Text = account.Webmail;
            }
            extra.AddRange(fields.Controls.Cast<Control>().Except(basic));
        }
        note = new Label { ForeColor = C.Muted, Font = text, AutoSize = false };
        fields.Controls.Add(note);
        error = new Label { ForeColor = C.Gold, Font = text, AutoSize = false, Bounds = Box(14, height - 91, full - 28, 38),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right };
        Controls.Add(error);
        remove = ActionButton(this, "remove", L.T("Remove", "Quitar"), 12, height - 46, 74, Delete);
        remove.ForeColor = C.Pink;
        remove.Visible = existing;
        var cancel = ActionButton(this, "cancel", L.T("Cancel", "Cancelar"), full - 186, height - 46, 83, () => DialogResult = DialogResult.Cancel);
        var ok = ActionButton(this, "save", L.T("Save", "Guardar"), full - 95, height - 46, 83, Submit);
        foreach (var b in new[] { remove, cancel, ok })
            b.Anchor = AnchorStyles.Bottom | (b == remove ? AnchorStyles.Left : AnchorStyles.Right);
        ok.BackColor = C.Green;
        ok.ForeColor = C.Canvas;
        AcceptButton = ok;
        CancelButton = cancel;
        heightLimit = maxHeight;
        Switch(useImap);
        Shown += (s, e) => name.Focus();
    }

    readonly int heightLimit;
    int Px(int units) { return (int)Math.Round(units * scale); }
    Rectangle Box(int x, int top, int width, int height) { return new Rectangle(Px(x), Px(top), Px(width), Px(height)); }

    Button ActionButton(Control parent, string id, string label, int x, int top, int w, Action run)
    {
        var b = new Button { Name = id, Text = label, AccessibleName = label, Bounds = Box(x, top, w, 34),
            Font = bold, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, BackColor = C.Soft, ForeColor = C.White };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => run();
        parent.Controls.Add(b);
        return b;
    }

    TextBox Field(string id, string caption, int length, int width, string file = null)
    {
        fields.Controls.Add(new Label { Text = caption, Font = bold, ForeColor = C.White, AutoSize = false, Bounds = Box(18, y, width, 23) });
        var field = new TextBox { Name = id, AccessibleName = caption, MaxLength = length,
            Font = text, BorderStyle = BorderStyle.None, BackColor = C.Soft, ForeColor = C.White };
        var surround = new Panel { BackColor = C.Soft, Bounds = Box(18, y + 23, file == null ? width : width - 49, 32) };
        field.Bounds = new Rectangle(Px(9), (surround.Height - field.PreferredHeight) / 2, surround.Width - Px(18), field.PreferredHeight);
        surround.Controls.Add(field);
        fields.Controls.Add(surround);
        if (file != null)
        {
            var b = ActionButton(fields, id + "-file", "…", width - 24, y + 22, 42, () =>
            {
                using (var dialog = new OpenFileDialog { Filter = file + "|" + file, CheckFileExists = true, Multiselect = false, RestoreDirectory = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK) field.Text = dialog.FileName;
            });
            b.AccessibleName = L.T("Select ", "Elegir ") + file;
        }
        y += 66;
        return field;
    }

    void Switch(bool local)
    {
        useImap = local;
        confirm = false;
        error.Text = "";
        fields.AutoScrollPosition = Point.Empty;
        foreach (var item in extra) item.Visible = local;
        if (!feed)
        {
            gmail.BackColor = local ? C.Soft : C.Blue;
            gmail.ForeColor = local ? C.White : C.Canvas;
            imap.BackColor = local ? C.Blue : C.Soft;
            imap.ForeColor = local ? C.Canvas : C.White;
            gmail.AccessibleName = "Gmail" + (!local ? L.T(" selected", " seleccionado") : "");
            imap.AccessibleName = "IMAP" + (local ? L.T(" selected", " seleccionado") : "");
        }
        note.Text = feed ? L.T("Use the direct RSS or Atom URL. Only public feeds, without passwords or access tokens.",
            "Usa la URL directa del RSS o Atom. Solo fuentes públicas, sin contraseñas ni claves de acceso.") :
            local ? L.T("Choose a trusted imap-email-mcp installation already configured for this address. Keep passwords in its credential store.",
                "Elige una instalación de confianza de imap-email-mcp configurada para esa cuenta. Las claves se quedan en el conector.") :
            L.T("Keep the Gmail Inbox tab open in your browser. Today only reads the unread count from its title.",
                "Deja abierta la pestaña Recibidos de Gmail en tu navegador. Hoy solo consulta el contador del título.");
        int end = local ? y : normal;
        int h = Math.Min(end + 188, Math.Max(276, heightLimit - 80));
        var old = Bounds;
        ClientSize = new Size(Px(full), Px(h));
        if (Visible)
        {
            var area = Screen.FromRectangle(old).WorkingArea;
            Top = Math.Max(area.Top, Math.Min(area.Bottom - Height, old.Top + (old.Height - Height) / 2));
        }
        note.Bounds = Box(18, end + 2, full - 54, 86);
        fields.AutoScrollMinSize = new Size(0, Px(end + 90));
    }

    void Delete()
    {
        if (!confirm)
        {
            confirm = true;
            error.Text = L.T("Press Remove again to remove this item from Today.", "Vuelve a pulsar Quitar para eliminarlo de Hoy.");
            return;
        }
        Commit(true);
    }

    void Submit()
    {
        confirm = false;
        string label = TodayText.Clean(name.Text, feed ? 36 : 32);
        string value = address.Text.Trim();
        if (label.Length == 0) { error.Text = L.T("Enter a display name.", "Escribe un nombre."); return; }
        if (feed)
        {
            if (!TodayText.WebLink(value) || new Uri(value).Fragment.Length != 0)
            { error.Text = L.T("Use a direct public HTTPS feed URL.", "Usa una URL pública HTTPS directa."); return; }
            Channel = new Interests.Channel { Name = label, Url = value };
        }
        else
        {
            Account = new Inbox { Name = label, Address = value, Type = useImap ? "imap" : "gmail" };
            if (!Inbox.Valid(new[] { Account })) { error.Text = L.T("Check the email address.", "Revisa la dirección de correo."); return; }
            if (useImap)
            {
                Account.Python = python.Text.Trim();
                Account.Connector = connector.Text.Trim();
                Account.Server = server.Text.Trim();
                Account.Webmail = webmail.Text.Trim();
                if (Account.Server.Length > 0 && Uri.CheckHostName(Account.Server) != UriHostNameType.Dns)
                { error.Text = L.T("Check the server name.", "Revisa el servidor."); return; }
                if (Account.Webmail.Length > 0 && !TodayText.WebLink(Account.Webmail))
                { error.Text = L.T("Webmail needs an HTTPS URL.", "El webmail necesita una URL HTTPS."); return; }
                if (!InboxReader.FileAt(Account.Python, "python.exe") || !InboxReader.FileAt(Account.Connector, "imap_mcp.py"))
                { error.Text = L.T("Choose python.exe and imap_mcp.py.", "Elige python.exe e imap_mcp.py."); return; }
            }
        }
        Commit(false);
    }

    void Commit(bool delete)
    {
        var message = Save(delete);
        if (message == null) DialogResult = DialogResult.OK;
        else error.Text = message;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { text.Dispose(); bold.Dispose(); }
    }
}
