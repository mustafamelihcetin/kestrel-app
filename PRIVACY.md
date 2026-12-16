# Kestrel privacy policy

Kestrel does not collect, store or send any personal information. The only things it sends are anonymous error reports (below), which you can turn off.

- Everything Kestrel looks at (startup programs, services, scheduled tasks, files and folders) stays on your PC.
- Kestrel has no account, no analytics, no ads and no tracking.
- Its own data stays on your PC: settings, History (the list of changes it made) and the `.reg` backups it takes before removing registry entries. They are in `%LocalAppData%\Kestrel`; when Kestrel runs as administrator, History and backups are in `%ProgramData%\Kestrel\<your account id>`, a folder only administrators can change. Registry backups can contain settings of the programs they belong to.
- The Microsoft Store copy keeps its data in the same folders, so it and the setup copy share one History. Removing the Store copy does not delete them; delete the folders yourself if you want them gone.
- Uninstalling asks whether to delete this data too; if you say no (or uninstall silently) it is kept, so a reinstall picks up where you left off. You can also delete those folders yourself at any time.
- Error reports: when Kestrel hits an unexpected error, it sends a short report to malthen.dev so the error can be fixed. The report has only the Kestrel version, the Windows version, the error type and where in Kestrel's code it happened. Your name, your PC's name, file names and folders are removed before sending; nothing else is sent and the server does not keep your IP address. The same error is sent at most once a day. Turn it off in **Settings › Care › About › Send error reports**.
- The copy from GitHub may ask GitHub once a day whether a newer version exists. That request carries only the app name and version. The Microsoft Store copy does not do this; the Store handles updates.

Questions: https://github.com/mustafamelihcetin/kestrel-app/issues

---

# Kestrel gizlilik politikası

Kestrel hiçbir kişisel bilgi toplamaz, saklamaz ya da göndermez; gönderdiği tek şey, kapatılabilen kimliksiz hata raporlarıdır. İncelediği her şey bilgisayarında kalır; hesap, analiz, reklam ya da takip yoktur. Kendi verileri (ayarlar, yaptığı değişikliklerin listesi ve kayıt defteri kaydı silmeden önce aldığı `.reg` yedekleri) yalnızca bilgisayarında, `%LocalAppData%\Kestrel` içinde durur; Kestrel yönetici olarak çalışırken geçmiş ve yedekler yalnızca yöneticilerin değiştirebildiği `%ProgramData%\Kestrel\<hesap kimliğin>` klasöründedir. Microsoft Store sürümü de verilerini aynı klasörlerde tutar, böylece kurulum sürümüyle tek bir Geçmiş paylaşır; Store sürümünü kaldırmak bu klasörleri silmez, istersen kendin silebilirsin. Kaldırırken bu verilerin de silinip silinmeyeceği sorulur; hayır dersen (ya da sessiz kaldırmada) saklanır ve yeniden kurunca kaldığın yerden devam eder. Beklenmedik bir hata olursa, düzeltilebilsin diye malthen.dev'e kısa bir hata raporu gönderir: yalnızca Kestrel ve Windows sürümü, hatanın türü ve Kestrel kodunun neresinde olduğu. Adın, bilgisayarının adı, dosya ve klasör adları göndermeden önce silinir; başka bir şey gönderilmez ve sunucu IP adresini saklamaz. Aynı hata günde en fazla bir kez gider. **Ayarlar › Bakım › Hakkında › Hata raporlarını gönder** ile kapatabilirsin. GitHub sürümü günde bir kez yalnızca uygulama adı ve sürümüyle yeni sürüm olup olmadığını sorar; Store sürümü bunu da yapmaz.
