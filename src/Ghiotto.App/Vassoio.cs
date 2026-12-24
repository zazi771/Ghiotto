using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Ghiotto.App;

/// <summary>L'icona a forma di gatto vicino all'orologio (insieme a volume e "rimozione sicura USB").</summary>
sealed class Vassoio : IDisposable
{
    readonly NotifyIcon icona;
    public event Action? Mostra, Impostazioni, Calendario, Esci;

    public Vassoio()
    {
        Icon ico;
        try { ico = new Icon(Path.Combine(Percorsi.App, "gatto.ico"), SystemInformation.SmallIconSize); }
        catch { ico = SystemIcons.Application; }
        var menu = new ContextMenuStrip { Font = new Font("Segoe UI", 11f) };
        menu.Items.Add("Mostra Ghiotto", null, (_, _) => Mostra?.Invoke());
        menu.Items.Add("Calendario", null, (_, _) => Calendario?.Invoke());
        menu.Items.Add("Impostazioni", null, (_, _) => Impostazioni?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Chiudi Ghiotto", null, (_, _) =>
        {
            if (MessageBox.Show("Vuoi chiudere Ghiotto?\nNon ti ricorderà più gli appuntamenti finché non lo riapri.", "Ghiotto",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Esci?.Invoke();
        });
        icona = new NotifyIcon { Icon = ico, Text = "Ghiotto", ContextMenuStrip = menu };
        icona.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Mostra?.Invoke(); };
    }

    public void Visibile(bool si) => icona.Visible = si;
    public void Fumetto(string titolo, string testo) { try { icona.ShowBalloonTip(5000, titolo, testo, ToolTipIcon.None); } catch { } }
    public void Dispose() { icona.Visible = false; icona.Dispose(); }
}
