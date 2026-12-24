using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevStatiSalutoPromemoriaTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Fact]
    public void SalutoPoiPromemoria_MentreBussa_NonDeveTornareAlSoloNome()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        TaskCompletionSource? attesa = null;
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? (attesa = new TaskCompletionSource()).Task : Task.CompletedTask;
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(3);
        var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        var sbagliati = new List<int>();
        for (int sec = 1; sec <= 30; sec++)
        {
            s.Passano(1);
            if (sec % 8 == 0 && attesa is { } x) { attesa = null; x.SetResult(); s.Conv.Finito().Wait(); }   // il "toc toc" ogni 8 s
            Assert.True(s.Conv.PromemoriaInCorso);
            if (s.Modo == ModoAscolto.ParolaMagica) sbagliati.Add(sec);
        }
        Assert.True(sbagliati.Count == 0, "promemoria in corso ma motore voce su 'solo il nome' ai secondi: " + string.Join(",", sbagliati) + Tutto(s));
    }
}