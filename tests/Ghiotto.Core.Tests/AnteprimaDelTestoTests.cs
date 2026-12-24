using System.Text;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>L'anteprima dei file di testo la fa Ghiotto (il visualizzatore dei testi di Windows bloccava le frecce):
/// qui la parte che decide che cosa mostrare dai primi byte del file.</summary>
public class AnteprimaDelTestoTests
{
    const string Frase = "Perché è così? Già: «più» caffè, città, €5.\nSeconda riga.";

    [Fact]
    public void Utf8_SenzaSegno() => Assert.Equal(Frase, Anteprime.TestoDelFile(Encoding.UTF8.GetBytes(Frase), false));

    [Fact]
    public void Utf8_ConIlSegnoInTesta()
    {
        var dati = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(Frase)).ToArray();
        Assert.Equal(Frase, Anteprime.TestoDelFile(dati, false));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Utf16_ConESenzaSegno_NeiDueVersi(bool piccolaPrima, bool conSegno)
    {
        var alfabeto = new UnicodeEncoding(bigEndian: !piccolaPrima, byteOrderMark: conSegno);
        string testo = "Appunti della riunione di condominio\ndel 12 marzo: presenti tutti.";
        var dati = alfabeto.GetPreamble().Concat(alfabeto.GetBytes(testo)).ToArray();
        Assert.Equal(testo, Anteprime.TestoDelFile(dati, false));
    }

    [Fact]
    public void IlVecchioAlfabetoDiWindows_AccentiEdEuro()
    {
        // "perché costa 5 €" scritto come lo scriveva il Blocco note di una volta (un byte per lettera)
        var dati = new byte[] { (byte)'p', (byte)'e', (byte)'r', (byte)'c', (byte)'h', 0xE9, (byte)' ', (byte)'c', (byte)'o', (byte)'s', (byte)'t', (byte)'a', (byte)' ', (byte)'5', (byte)' ', 0x80 };
        Assert.Equal("perché costa 5 €", Anteprime.TestoDelFile(dati, false));
    }

    [Fact]
    public void ACapoDiWindows_DiventanoSemplici() =>
        Assert.Equal("uno\ndue\ntre\n", Anteprime.TestoDelFile(Encoding.UTF8.GetBytes("uno\r\ndue\rtre\n"), false));

    [Fact]
    public void FileVuoto_TestoVuoto() => Assert.Equal("", Anteprime.TestoDelFile(Array.Empty<byte>(), false));

    [Fact]
    public void NienteByte_NienteTesto() => Assert.Null(Anteprime.TestoDelFile(null, false));

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 1, 0, 0, 0, 1, 0, 8, 6, 0, 0, 0 })]      // una figura
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0, 3, 0, 0, 0, 4, 0, 0, 0, 0xFF, 0xFF, 0, 0, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0x40, 0, 0, 0 })]                          // un programma
    [InlineData(new byte[] { 0x50, 0x4B, 3, 4, 0x14, 0, 0, 0, 8, 0, 0x21, 0x3A, 0x99, 0x5B, 1, 2, 3, 4, 5, 6, 7, 8, 0x1F, 0x1E, 0x1D, 0x1C, 0x1B, 0x10 })]        // un archivio
    public void NonEUnTesto(byte[] dati) => Assert.Null(Anteprime.TestoDelFile(dati, false));

    [Fact]
    public void ByteACaso_SenzaZeri_MaPieniDiComandi_NonEUnTesto()
    {
        var dati = new byte[2000];
        for (int i = 0; i < dati.Length; i++) dati[i] = (byte)(1 + i % 8);      // tutti caratteri di comando
        Assert.Null(Anteprime.TestoDelFile(dati, false));
    }

    [Fact]
    public void QualcheCarattereStrano_InUnTestoVero_SiToglie()
    {
        var t = Anteprime.TestoDelFile(Encoding.UTF8.GetBytes("riga uno\u0001\nriga due\tcon la tabulazione\n" + new string('a', 500)), false);
        Assert.StartsWith("riga uno\nriga due\tcon la tabulazione\n", t);
    }

    [Fact]
    public void UnCarattereTagliatoAMetaInFondo_NonRompeENonSporca()
    {
        // si legge solo l'inizio del file: l'ultimo carattere ("è", due byte) puo' restare a meta'
        var tutto = Encoding.UTF8.GetBytes("prima riga\nseconda riga con la è");
        var t = Anteprime.TestoDelFile(tutto[..^1], true);
        Assert.Equal("prima riga\n…\n" + Anteprime.TestoContinua, t);
    }

    [Fact]
    public void IlFilePiuLungoDeiByteLetti_DiceCheContinua()
    {
        var t = Anteprime.TestoDelFile(Encoding.UTF8.GetBytes("uno\ndue\ntre"), true);
        Assert.Equal("uno\ndue\n…\n" + Anteprime.TestoContinua, t);
    }

    [Fact]
    public void UnFileEnorme_SiTagliaAFineRiga_EDiceCheContinua()
    {
        var sb = new StringBuilder();
        for (int i = 0; sb.Length < Anteprime.MaxTesto + 50_000; i++) sb.Append("riga numero ").Append(i).Append(" di un registro lunghissimo\n");
        var t = Anteprime.TestoDelFile(Encoding.UTF8.GetBytes(sb.ToString()), false)!;
        Assert.True(t.Length <= Anteprime.MaxTesto + Anteprime.TestoContinua.Length + 3, t.Length.ToString());
        Assert.EndsWith(" di un registro lunghissimo\n…\n" + Anteprime.TestoContinua, t);
        Assert.StartsWith("riga numero 0 di un registro lunghissimo\nriga numero 1 ", t);
    }

    [Fact]
    public void UnaSolaRigaLunghissima_SiTagliaLoStesso()
    {
        var t = Anteprime.TestoDelFile(Encoding.UTF8.GetBytes(new string('x', Anteprime.MaxTesto + 10)), false)!;
        Assert.Equal(new string('x', Anteprime.MaxTesto) + "\n…\n" + Anteprime.TestoContinua, t);
    }

    [Fact]
    public void UnTestoCorto_ResistaComEra_SenzaAggiunte() =>
        Assert.Equal("#include <iostream>\nint main() { return 0; }\n", Anteprime.TestoDelFile(Encoding.ASCII.GetBytes("#include <iostream>\r\nint main() { return 0; }\r\n"), false));
}
