# Kestrel privacy policy

Kestrel does not collect personal information. Nothing about you or your files leaves your PC unless you choose it.

- Everything Kestrel looks at (startup programs, services, scheduled tasks, files and folders) stays on your PC.
- Kestrel has no account, no analytics, no ads and no tracking.
- Its own data stays on your PC: settings, History (the list of changes it made) and the `.reg` backups it takes before removing registry entries. They are in `%LocalAppData%\Kestrel`; when Kestrel runs as administrator, History and backups are in `%ProgramData%\Kestrel\<your account id>`, a folder only administrators can change. Registry backups can contain settings of the programs they belong to.
- Uninstalling asks whether to delete this data too; if you say no (or uninstall silently) it is kept, so a reinstall picks up where you left off. You can also delete those folders yourself at any time.
- Error reports are off until you agree. When Kestrel hits an unexpected error it asks whether to send that one error to malthen.dev; you can also allow all of them in **Settings › Care › About › Send error reports**, and turn that off again at any time. A report has the Kestrel version, the Windows version, the error type and message, and where in Kestrel's code it happened. Your user name, your PC's name and folder paths are removed before sending, and the server does not keep your IP address. The same error is sent at most once a day.
- Kestrel may ask GitHub once a day whether a newer version exists. That request carries only the app name and version. Turn it off in **Settings › Care › About**.
- Cleaning rules: when you open the Cleanup page, Kestrel downloads lists of cache folders (data, not programs) at most once a day from GitHub: its own list and the community list [Winapp2](https://github.com/MoscaDotTo/Winapp2). Nothing about your PC is sent.
- Looking something up: the "Search online" and VirusTotal buttons on the Startup page open your browser with the program's name or its file fingerprint. This happens only when you press them.
- Like any website, GitHub and malthen.dev see the IP address of a connection made to them.

Questions: https://github.com/mustafamelihcetin/kestrel-app/issues

---

# Kestrel gizlilik politikası

Kestrel kişisel bilgi toplamaz; sen seçmedikçe seninle ya da dosyalarınla ilgili hiçbir şey bilgisayarından çıkmaz. İncelediği her şey bilgisayarında kalır; hesap, analiz, reklam ya da takip yoktur. Kendi verileri (ayarlar, yaptığı değişikliklerin listesi ve kayıt defteri kaydı silmeden önce aldığı `.reg` yedekleri) yalnızca bilgisayarında, `%LocalAppData%\Kestrel` içinde durur; Kestrel yönetici olarak çalışırken geçmiş ve yedekler yalnızca yöneticilerin değiştirebildiği `%ProgramData%\Kestrel\<hesap kimliğin>` klasöründedir. Kaldırırken bu verilerin de silinip silinmeyeceği sorulur; hayır dersen (ya da sessiz kaldırmada) saklanır ve yeniden kurunca kaldığın yerden devam eder. Hata raporları sen onay verene kadar kapalıdır: beklenmedik bir hatada Kestrel o hatayı malthen.dev'e göndermek isteyip istemediğini sorar; hepsine **Ayarlar › Bakım › Hakkında › Hata raporlarını gönder** ile izin verebilir, istediğin an geri alabilirsin. Raporda Kestrel ve Windows sürümü, hatanın türü ve iletisi ve Kestrel kodunun neresinde olduğu bulunur. Kullanıcı adın, bilgisayarının adı ve klasör yolları göndermeden önce silinir; sunucu IP adresini saklamaz. Aynı hata günde en fazla bir kez gider. Temizlik sayfasını açtığında Kestrel, günde en fazla bir kez GitHub'dan önbellek klasörü listeleri (program değil, veri) indirir: kendi listesi ve topluluk listesi Winapp2. Başlangıç sayfasındaki “İnternette ara” ve VirusTotal düğmeleri yalnız sen basınca tarayıcını programın adı ya da dosya parmak iziyle açar. Her web sitesi gibi GitHub ve malthen.dev de bağlantının IP adresini görür. Kestrel günde bir kez yalnızca uygulama adı ve sürümüyle yeni sürüm olup olmadığını sorar; **Ayarlar › Bakım › Hakkında** bölümünden kapatabilirsin.
