namespace Kestrel.Core.Cleanup;

/// <summary>Safe: nothing you'd miss. Mild: something gets slower for a while. Permanent: can't be
/// brought back. Skip: not worth it right now.</summary>
public enum AdviceLevel { Safe, Mild, Permanent, Skip }

public sealed record CleanAdvice(AdviceLevel Level, string Text, bool Preselect);

/// <summary>Advice from what was actually found, in calm, plain words: the same folder can be
/// worth cleaning on one PC and not on another (7 MB of crash dumps: keep; 4 GB: maybe not).</summary>
public static class CleanupAdvice
{
    const long MB = 1L << 20, GB = 1L << 30;

    public static CleanAdvice For(CleanTarget t, long bytes)
    {
        if (bytes == 0) return new(AdviceLevel.Skip, Loc.T("Already empty.", "Zaten boş."), false);
        if (t.IsRecycleBin)
            return new(AdviceLevel.Permanent, Loc.T($"Files you deleted ({Format.Bytes(bytes)}). Once emptied they can't be restored — check it first if unsure.",
                                                    $"Sildiğin dosyalar ({Format.Bytes(bytes)}). Boşaltınca geri getirilemez — emin değilsen önce içine bak."), false);
        switch (t.Id)
        {
            case "minidumps":
                return bytes < 500 * MB
                    ? new(AdviceLevel.Skip, Loc.T($"Small ({Format.Bytes(bytes)}). Better kept: they explain why Windows crashed.",
                                                  $"Küçük ({Format.Bytes(bytes)}). Saklaman daha iyi: Windows'un neden çöktüğünü anlatırlar."), false)
                    : new(AdviceLevel.Mild, Loc.T($"Takes {Format.Bytes(bytes)}. Fine to clean once you no longer need to know why it crashed.",
                                                  $"{Format.Bytes(bytes)} yer kaplıyor. Çökmelerin nedenini artık merak etmiyorsan temizleyebilirsin."), false);
            case "shaders":
                return bytes < 2 * GB
                    ? new(AdviceLevel.Skip, Loc.T("Small; games load faster with it. No need.", "Küçük; oyunlar bununla daha hızlı açılır. Gerek yok."), false)
                    : new(AdviceLevel.Mild, Loc.T($"Large ({Format.Bytes(bytes)}). Games rebuild it — the first launch of each game may be a little slower.",
                                                  $"Büyük ({Format.Bytes(bytes)}). Oyunlar bunu yeniden oluşturur — her oyunun ilk açılışı biraz yavaş olabilir."), false);
            case "thumbs":
                return bytes < 500 * MB
                    ? new(AdviceLevel.Skip, Loc.T("Small; it makes folders with photos open faster. No need.", "Küçük; fotoğraflı klasörlerin hızlı açılmasını sağlar. Gerek yok."), false)
                    : new(AdviceLevel.Mild, Loc.T("Picture previews are redrawn as you browse; folders may feel slower for a bit.", "Resim önizlemeleri gezdikçe yeniden çizilir; klasörler kısa süre yavaş gelebilir."), false);
            case "wu-download":
                return new(AdviceLevel.Mild, Loc.T("Leftovers of installed updates. Clean when Windows isn't updating.", "Kurulmuş güncellemelerin artıkları. Windows güncelleme yapmıyorken temizle."), bytes > GB);
            case "dev-caches" or "gradle":
                return new(AdviceLevel.Mild, Loc.T("Downloads again when a project needs it; the next build takes longer.", "Bir proje gerektiğinde yeniden iner; sonraki derleme biraz uzun sürer."), false);
        }
        if (bytes < 10 * MB)
            return new(AdviceLevel.Skip, Loc.T($"Only {Format.Bytes(bytes)} — cleaning it won't make a difference.", $"Yalnızca {Format.Bytes(bytes)} — temizlemek fark yaratmaz."), false);
        if (t.Community)
            return new(AdviceLevel.Mild, Loc.T("From the Winapp2 community list, not checked by Kestrel. The app rebuilds it.",
                                               "Winapp2 topluluk listesinden; Kestrel tek tek denetlemedi. Uygulama bunu yeniden oluşturur."), false);
        // The "Safe" badge says it all; no sentence needed.
        return new(AdviceLevel.Safe, "", t.DefaultOn);
    }

    public static string Label(AdviceLevel l) => l switch
    {
        AdviceLevel.Safe => Loc.T("Safe", "Güvenli"),
        AdviceLevel.Mild => Loc.T("Good to know", "Bilmekte fayda var"),
        AdviceLevel.Permanent => Loc.T("Permanent", "Kalıcı"),
        _ => Loc.T("No need", "Gerek yok"),
    };
}
