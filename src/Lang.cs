using System;
using System.Collections.Generic;
using System.Globalization;

namespace Companian
{
    /// <summary>Runtime-switchable UI translations. Column order: tr, en, de, es, fr.</summary>
    internal static class Lang
    {
        public static readonly string[] Codes = { "tr", "en", "de", "es", "fr" };
        public static readonly string[] Names = { "Türkçe", "English", "Deutsch", "Español", "Français" };

        private static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>();
        private static int current = 1;

        public static event EventHandler Changed;

        public static string Code
        {
            get { return Codes[current]; }
        }

        public static int Index
        {
            get { return current; }
        }

        public static void Set(string code)
        {
            int i = Array.IndexOf(Codes, code);
            current = i < 0 ? 1 : i;
            EventHandler h = Changed;
            if (h != null) h(null, EventArgs.Empty);
        }

        public static string DetectDefault()
        {
            string c = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return Array.IndexOf(Codes, c) >= 0 ? c : "en";
        }

        public static string T(string key)
        {
            string[] v;
            if (!map.TryGetValue(key, out v)) return key;
            return current < v.Length && !string.IsNullOrEmpty(v[current]) ? v[current] : v[1];
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }

        private static void A(string key, string tr, string en, string de, string es)
        {
            map[key] = new[] { tr, en, de, es };
        }

        private static void AF(string key, string fr)
        {
            string[] values;
            if (!map.TryGetValue(key, out values)) return;
            map[key] = new[] { values[0], values[1], values[2], values[3], fr };
        }

        static Lang()
        {
            // Navigation
            A("nav_clicker", "Otomatik Tıklayıcı", "Auto Clicker", "Auto-Klicker", "Autoclic");
            A("nav_shutdown", "Kapatma Zamanlayıcı", "Shutdown Timer", "Herunterfahr-Timer", "Apagado programado");
            A("nav_awake", "Uyanık Tut", "Keep Awake", "Wach halten", "Mantener activo");
            A("nav_reminder", "Hatırlatıcı", "Reminders", "Erinnerungen", "Recordatorios");
            A("nav_setup", "Toplu Kurulum", "Bulk Install", "Massen-Setup", "Instalación masiva");
            A("nav_drop", "AirDrop / Paylaşım", "AirDrop / File Drop", "AirDrop / Freigabe", "AirDrop / Compartir");
            A("nav_settings", "Ayarlar", "Settings", "Einstellungen", "Ajustes");

            // Units
            A("unit_h", "sa", "h", "Std", "h");
            A("unit_m", "dk", "min", "Min", "min");
            A("unit_s", "sn", "s", "s", "s");
            A("unit_ms", "ms", "ms", "ms", "ms");

            // Auto clicker
            A("clk_sub", "Seçtiğin yere, istediğin hızda ve sayıda otomatik tıklar.",
                "Clicks automatically at the spot, speed and count you choose.",
                "Klickt automatisch an der gewählten Stelle, in Tempo und Anzahl nach Wahl.",
                "Hace clic automáticamente en el lugar, ritmo y cantidad que elijas.");
            A("clk_card_pos", "Tıklama konumu", "Click position", "Klickposition", "Posición del clic");
            A("clk_pos_cursor", "İmlecin bulunduğu yer", "Wherever the cursor is", "Aktuelle Mausposition", "Donde esté el cursor");
            A("clk_pos_fixed", "Sabit konum:", "Fixed position:", "Feste Position:", "Posición fija:");
            A("clk_pos_window", "Pencere içindeki konumu izle", "Track a position inside a window", "Position im Fenster verfolgen", "Seguir una posición dentro de una ventana");
            A("clk_window_pick", "Pencerede hedef seç (3 sn)", "Pick a target in a window (3 s)", "Ziel im Fenster wählen (3 s)", "Elegir objetivo en una ventana (3 s)");
            A("clk_window_hint", "Hedefi seçmek için düğmeye bas, 3 saniye içinde pencere içindeki noktaya gel. Pencere taşınırsa hedef de taşınır; seçim uygulama kapanana kadar geçerlidir.", "Click the button, then point at a spot inside the window within 3 seconds. The target follows the window and stays selected until Companian closes.", "Klicken Sie auf die Schaltfläche und zeigen Sie binnen 3 Sekunden auf eine Stelle im Fenster. Das Ziel folgt dem Fenster und bleibt bis zum Schließen von Companian ausgewählt.", "Pulsa el botón y señala un punto de la ventana en 3 segundos. El objetivo sigue a la ventana y permanece seleccionado hasta cerrar Companian.");
            A("clk_window_invalid", "Hedef pencere bulunamadı. Tekrar seç.", "Target window not found. Pick again.", "Zielfenster nicht gefunden. Erneut wählen.", "Ventana objetivo no encontrada. Elígela de nuevo.");
            A("clk_window_selected", "Hedef pencere: {0} (+{1}, +{2})", "Target window: {0} (+{1}, +{2})", "Zielfenster: {0} (+{1}, +{2})", "Ventana objetivo: {0} (+{1}, +{2})");
            A("clk_window_none", "Henüz pencere hedefi seçilmedi.", "No window target selected yet.", "Noch kein Fensterziel ausgewählt.", "Aún no hay una ventana seleccionada.");
            A("clk_input_fail", "Windows tıklamayı hedefe iletemedi. Hedef uygulama yönetici olarak çalışıyorsa Companian'ı da yönetici olarak aç.", "Windows could not send the click. If the target app runs as administrator, run Companian as administrator too.", "Windows konnte den Klick nicht senden. Wenn die Ziel-App als Administrator läuft, starten Sie auch Companian als Administrator.", "Windows no pudo enviar el clic. Si la aplicación de destino se ejecuta como administrador, inicia también Companian como administrador.");
            A("clk_pick", "Konum seç (3 sn)", "Pick position (3 s)", "Position wählen (3 s)", "Elegir posición (3 s)");
            A("clk_picking", "İmleci hedefe götür: {0}...", "Move the cursor to the target: {0}...", "Maus zum Ziel bewegen: {0}...", "Mueve el cursor al objetivo: {0}...");
            A("clk_pick_hint", "İpucu: F8'e basarak imlecin olduğu yeri anında kaydedebilirsin.",
                "Tip: press F8 to save the current cursor position instantly.",
                "Tipp: Mit F8 wird die aktuelle Mausposition sofort gespeichert.",
                "Consejo: pulsa F8 para guardar al instante la posición del cursor.");
            A("clk_live", "İmleç şu an: {0}, {1}", "Cursor now: {0}, {1}", "Maus jetzt: {0}, {1}", "Cursor ahora: {0}, {1}");
            A("clk_card_click", "Tıklama", "Click", "Klick", "Clic");
            A("clk_button", "Fare tuşu:", "Mouse button:", "Maustaste:", "Botón:");
            A("btn_left", "Sol", "Left", "Links", "Izquierdo");
            A("btn_right", "Sağ", "Right", "Rechts", "Derecho");
            A("btn_middle", "Orta", "Middle", "Mitte", "Central");
            A("clk_type", "Tür:", "Type:", "Art:", "Tipo:");
            A("clk_single", "Tek tık", "Single click", "Einfachklick", "Clic simple");
            A("clk_double", "Çift tık", "Double click", "Doppelklick", "Doble clic");
            A("clk_interval", "Her tıklama arası:", "Time between clicks:", "Zeit zwischen Klicks:", "Tiempo entre clics:");
            A("clk_rate", "≈ saniyede {0} tıklama", "≈ {0} clicks per second", "≈ {0} Klicks pro Sekunde", "≈ {0} clics por segundo");
            A("clk_card_repeat", "Ne kadar tıklansın?", "How long to click?", "Wie lange klicken?", "¿Cuánto tiempo?");
            A("clk_rep_count", "Belirli sayıda tıkla:", "Click a set number of times:", "Feste Anzahl Klicks:", "Número fijo de clics:");
            A("clk_rep_duration", "Belirli süre boyunca tıkla (sn):", "Click for a duration (s):", "Für eine Dauer klicken (s):", "Hacer clic durante (s):");
            A("clk_rep_infinite", "Sonsuz (durdurana kadar)", "Forever (until stopped)", "Endlos (bis zum Stopp)", "Infinito (hasta detener)");
            A("clk_delay", "Başlamadan önce bekle (sn):", "Wait before starting (s):", "Vor dem Start warten (s):", "Esperar antes de empezar (s):");
            A("clk_start", "Başlat  (F6)", "Start  (F6)", "Start  (F6)", "Iniciar  (F6)");
            A("clk_stop", "Durdur  (F6)", "Stop  (F6)", "Stopp  (F6)", "Detener  (F6)");
            A("clk_idle", "Hazır. F6 ile her yerden başlatıp durdurabilirsin.", "Ready. Press F6 anywhere to start or stop.",
                "Bereit. F6 startet und stoppt von überall.", "Listo. Pulsa F6 en cualquier lugar para iniciar o detener.");
            A("clk_running", "Çalışıyor: {0} tıklama", "Running: {0} clicks", "Läuft: {0} Klicks", "En marcha: {0} clics");
            A("clk_waiting", "{0} sn sonra başlıyor...", "Starting in {0} s...", "Start in {0} s...", "Empieza en {0} s...");
            A("clk_done", "Bitti: toplam {0} tıklama", "Done: {0} clicks in total", "Fertig: insgesamt {0} Klicks", "Terminado: {0} clics en total");
            A("clk_bad_interval", "Tıklama aralığı en az 1 ms olmalı.", "The click interval must be at least 1 ms.",
                "Das Klickintervall muss mindestens 1 ms betragen.", "El intervalo debe ser de al menos 1 ms.");
            A("clk_hotkey_fail", "{0} kısayolu başka bir program tarafından kullanılıyor.", "The {0} hotkey is already used by another program.",
                "Das Tastenkürzel {0} wird bereits von einem anderen Programm verwendet.", "El atajo {0} ya lo usa otro programa.");

            // Click sequence
            A("clk_pos_sequence", "Konum listesi (sırayla tıkla)", "A list of positions (click in order)",
                "Positionsliste (der Reihe nach klicken)", "Lista de posiciones (clic en orden)");
            A("seq_card", "Tıklama sırası", "Click sequence", "Klickfolge", "Secuencia de clics");
            A("seq_col_no", "#", "#", "#", "#");
            A("seq_col_x", "X", "X", "X", "X");
            A("seq_col_y", "Y", "Y", "Y", "Y");
            A("seq_col_button", "Tuş", "Button", "Taste", "Botón");
            A("seq_col_type", "Tür", "Type", "Art", "Tipo");
            A("seq_col_delay", "Sonra bekle", "Wait after", "Danach warten", "Esperar después");
            A("seq_delay", "Tıklamadan sonra bekle:", "Wait after the click:", "Nach dem Klick warten:", "Esperar tras el clic:");
            A("seq_add", "Listeye ekle", "Add to list", "Hinzufügen", "Añadir");
            A("seq_update", "Seçiliyi güncelle", "Update selected", "Auswahl ändern", "Actualizar selección");
            A("seq_remove", "Sil", "Remove", "Entfernen", "Quitar");
            A("seq_clear", "Temizle", "Clear", "Leeren", "Vaciar");
            A("seq_up", "▲ Yukarı", "▲ Up", "▲ Hoch", "▲ Subir");
            A("seq_down", "▼ Aşağı", "▼ Down", "▼ Runter", "▼ Bajar");
            A("seq_save", "Kaydet (.json)...", "Save (.json)...", "Speichern (.json)...", "Guardar (.json)...");
            A("seq_load", "Yükle (.json)...", "Load (.json)...", "Laden (.json)...", "Cargar (.json)...");
            A("seq_save_title", "Tıklama sırasını kaydet", "Save click sequence", "Klickfolge speichern", "Guardar secuencia de clics");
            A("seq_load_title", "Tıklama sırası yükle", "Load click sequence", "Klickfolge laden", "Cargar secuencia de clics");
            A("seq_hint", "F8 imlecin olduğu yeri yukarıdaki tuş, tür ve bekleme ile listeye yeni adım olarak ekler. Bekleme, o adımdaki tıklamadan sonra uygulanır.",
                "F8 adds the cursor position as a new step, using the button, type and wait above. The wait happens after that step's click.",
                "F8 fügt die Mausposition als neuen Schritt mit Taste, Art und Wartezeit von oben hinzu. Gewartet wird nach dem Klick dieses Schritts.",
                "F8 añade la posición del cursor como un paso nuevo, con el botón, tipo y espera de arriba. La espera ocurre tras el clic de ese paso.");
            A("seq_info", "{0} adım · bir tur ≈ {1}", "{0} steps · one round ≈ {1}", "{0} Schritte · eine Runde ≈ {1}", "{0} pasos · una vuelta ≈ {1}");
            A("seq_info_empty", "Liste boş. İmleci bir yere götürüp F8'e bas.", "The list is empty. Point at a spot and press F8.",
                "Die Liste ist leer. Zeig auf eine Stelle und drück F8.", "La lista está vacía. Señala un punto y pulsa F8.");
            A("seq_rep_rounds", "Listeyi belirli sayıda tekrarla:", "Repeat the list a set number of times:",
                "Liste feste Anzahl wiederholen:", "Repetir la lista un número de veces:");
            A("seq_running", "Çalışıyor: tur {0} · adım {1}/{2} · {3} tıklama", "Running: round {0} · step {1}/{2} · {3} clicks",
                "Läuft: Runde {0} · Schritt {1}/{2} · {3} Klicks", "En marcha: vuelta {0} · paso {1}/{2} · {3} clics");
            A("seq_empty", "Tıklama listesi boş. Önce en az bir konum ekle (F8).", "The click list is empty. Add at least one position first (F8).",
                "Die Klickliste ist leer. Füge zuerst mindestens eine Position hinzu (F8).", "La lista está vacía. Añade antes al menos una posición (F8).");
            A("seq_zero_delay", "Listedeki bekleme sürelerinin toplamı en az 1 ms olmalı.", "The waits in the list must add up to at least 1 ms.",
                "Die Wartezeiten der Liste müssen zusammen mindestens 1 ms ergeben.", "Las esperas de la lista deben sumar al menos 1 ms.");
            A("seq_clear_confirm", "Listedeki tüm adımlar silinsin mi?", "Remove all steps from the list?",
                "Alle Schritte aus der Liste entfernen?", "¿Quitar todos los pasos de la lista?");
            A("seq_load_fail", "Dosya yüklenemedi:\n{0}", "Could not load the file:\n{0}", "Datei konnte nicht geladen werden:\n{0}", "No se pudo cargar el archivo:\n{0}");
            A("seq_err_json", "Geçerli bir JSON dosyası değil.", "This is not a valid JSON file.", "Keine gültige JSON-Datei.", "No es un archivo JSON válido.");
            A("seq_err_nosteps", "Dosyada \"steps\" listesi bulunamadı.", "The file has no \"steps\" list.", "Die Datei enthält keine \"steps\"-Liste.", "El archivo no tiene una lista \"steps\".");
            A("seq_err_step", "{0}. adım geçersiz (x, y, button, clicks, delay_ms).", "Step {0} is invalid (x, y, button, clicks, delay_ms).",
                "Schritt {0} ist ungültig (x, y, button, clicks, delay_ms).", "El paso {0} no es válido (x, y, button, clicks, delay_ms).");

            // Bulk install
            A("nav_setup_title", "Toplu Kurulum Yöneticisi", "Bulk Install Manager", "Massen-Installationsmanager", "Gestor de instalación masiva");
            A("su_sub", "Seçtiğin programları winget ve kendi kurulum dosyalarınla sırayla kurar. Format sonrası tek tıkla hazır ol.",
                "Installs the programs you pick one after another, with winget or your own setup files. Be ready in one click after a fresh install.",
                "Installiert die gewählten Programme nacheinander, per winget oder mit eigenen Setup-Dateien. Nach einer Neuinstallation mit einem Klick bereit.",
                "Instala uno tras otro los programas que elijas, con winget o con tus propios instaladores. Listo en un clic tras formatear.");
            A("su_start", "Seçilenleri kur", "Install selected", "Auswahl installieren", "Instalar selección");
            A("su_stop", "Durdur", "Stop", "Stopp", "Detener");
            A("su_checking_winget", "winget denetleniyor...", "Checking winget...", "winget wird geprüft...", "Comprobando winget...");
            A("su_idle", "{0} program seçili.", "{0} programs selected.", "{0} Programme ausgewählt.", "{0} programas seleccionados.");
            A("su_running", "Kuruluyor {0}/{1}: {2}", "Installing {0}/{1}: {2}", "Installiere {0}/{1}: {2}", "Instalando {0}/{1}: {2}");
            A("su_stopping", "{0} bitince duracak...", "Stopping after {0}...", "Stoppt nach {0}...", "Se detendrá tras {0}...");
            A("su_summary", "Bitti: {0} kuruldu · {1} zaten vardı · {2} kurulamadı", "Done: {0} installed · {1} already there · {2} not installed",
                "Fertig: {0} installiert · {1} schon vorhanden · {2} nicht installiert", "Listo: {0} instalados · {1} ya estaban · {2} sin instalar");
            A("su_nothing", "Listede seçili program yok.", "No programs are selected.", "Keine Programme ausgewählt.", "No hay programas seleccionados.");
            A("su_no_winget", "winget (Windows Paket Yöneticisi) bulunamadı. Microsoft Store'daki \"Uygulama Yükleyicisi\" ile gelir.\n\nMağaza sayfası açılsın mı?",
                "winget (Windows Package Manager) was not found. It comes with \"App Installer\" from the Microsoft Store.\n\nOpen the Store page?",
                "winget (Windows-Paket-Manager) wurde nicht gefunden. Es kommt mit dem \"App-Installer\" aus dem Microsoft Store.\n\nStore-Seite öffnen?",
                "No se encontró winget (Administrador de paquetes de Windows). Viene con \"Instalador de aplicación\" de Microsoft Store.\n\n¿Abrir la página de la Store?");
            A("su_no_winget_short", "winget bulunamadı.", "winget was not found.", "winget wurde nicht gefunden.", "No se encontró winget.");
            A("su_card_list", "Kurulacak programlar", "Programs to install", "Zu installierende Programme", "Programas a instalar");
            A("su_col_name", "Program", "Program", "Programm", "Programa");
            A("su_col_source", "Kaynak", "Source", "Quelle", "Origen");
            A("su_col_status", "Durum", "Status", "Status", "Estado");
            A("su_col_id", "Winget kimliği", "Winget ID", "Winget-ID", "ID de winget");
            A("su_col_version", "Sürüm", "Version", "Version", "Versión");
            A("su_all", "Tümünü seç", "Select all", "Alle", "Todos");
            A("su_none_btn", "Hiçbiri", "None", "Keine", "Ninguno");
            A("su_save", "Listeyi kaydet (.json)...", "Save list (.json)...", "Liste speichern (.json)...", "Guardar lista (.json)...");
            A("su_load", "Liste yükle (.json)...", "Load list (.json)...", "Liste laden (.json)...", "Cargar lista (.json)...");
            A("su_save_title", "Kurulum listesini kaydet", "Save install list", "Installationsliste speichern", "Guardar lista de instalación");
            A("su_load_title", "Kurulum listesi yükle", "Load install list", "Installationsliste laden", "Cargar lista de instalación");
            A("su_default_file", "kurulum-listesi.json", "install-list.json", "installationsliste.json", "lista-instalacion.json");
            A("su_list_hint", "İpucu: listeyi format atmadan önce D: sürücüsüne ya da USB belleğe kaydet; yeni kurulumda yükleyip tek tıkla kur.",
                "Tip: save the list to another drive or a USB stick before you reinstall Windows, then load it and install everything in one click.",
                "Tipp: Speichere die Liste vor der Neuinstallation auf einem anderen Laufwerk oder USB-Stick, lade sie danach und installiere alles mit einem Klick.",
                "Consejo: guarda la lista en otra unidad o en un USB antes de reinstalar Windows; luego cárgala e instala todo en un clic.");
            A("su_card_add", "Listeye program ekle", "Add programs to the list", "Programme hinzufügen", "Añadir programas");
            A("su_search_label", "winget'te ara:", "Search winget:", "In winget suchen:", "Buscar en winget:");
            A("su_search", "Ara", "Search", "Suchen", "Buscar");
            A("su_searching", "Aranıyor...", "Searching...", "Suche...", "Buscando...");
            A("su_no_results", "Sonuç bulunamadı.", "No results.", "Keine Ergebnisse.", "Sin resultados.");
            A("su_add_winget", "Seçileni listeye ekle", "Add selected to the list", "Auswahl hinzufügen", "Añadir selección");
            A("su_search_hint", "Bir sonucu çift tıklayarak da ekleyebilirsin. Kimliği biliyorsan (ör. Google.Chrome) arama kutusuna yazıp doğrudan ekle.",
                "You can also double-click a result. If you know the ID (e.g. Google.Chrome), type it in the box and add it directly.",
                "Du kannst ein Ergebnis auch doppelklicken. Kennst du die ID (z. B. Google.Chrome), tippe sie ein und füge sie direkt hinzu.",
                "También puedes hacer doble clic en un resultado. Si conoces el ID (p. ej. Google.Chrome), escríbelo y añádelo directamente.");
            A("su_add_file", "Kurulum dosyası seç ve listeye ekle...", "Choose installer files and add to list...",
                "Installationsdateien auswählen und zur Liste hinzufügen...", "Elegir instaladores y añadir a la lista...");
            A("su_add_file_title", "Kurulum dosyalarını seç", "Choose setup files", "Setup-Dateien auswählen", "Elegir instaladores");
            A("su_args", "Parametreler:", "Arguments:", "Parameter:", "Parámetros:");
            A("su_args_apply", "Uygula", "Apply", "Übernehmen", "Aplicar");
            A("su_file_hint", "EXE, MSI, MSIX, MSIXBundle, APPX ve APPXBundle dosyaları eklenebilir. Dosya seçimi onu yalnızca listeye ekler; kurulumu başlatmak için üstteki Seçilenleri kur düğmesine bas. Yönetici izni isteyen programlar bu izin olmadan kurulamaz.",
                "Add EXE, MSI, MSIX, MSIXBundle, APPX and APPXBundle files. Choosing a file only adds it to the list; press Install selected above to start. Programs that require administrator rights cannot install without them.",
                "Du kannst EXE-, MSI-, MSIX-, MSIXBundle-, APPX- und APPXBundle-Dateien hinzufügen. Die Auswahl fügt die Datei nur zur Liste hinzu. Zum Start auf „Auswahl installieren“ klicken. Programme mit Adminbedarf lassen sich ohne diese Rechte nicht installieren.",
                "Puedes añadir archivos EXE, MSI, MSIX, MSIXBundle, APPX y APPXBundle. Al elegir un archivo solo se añade a la lista. Pulsa «Instalar selección» para iniciar. Los programas que requieren administrador no se pueden instalar sin esos permisos.");
            A("su_files_queued", "{0} kurulum dosyası listeye eklendi ve seçildi. Başlatmak için “Seçilenleri kur” düğmesine bas.", "{0} installer file(s) added and selected. Press “Install selected” to start.", "{0} Installationsdatei(en) hinzugefügt und ausgewählt. Zum Start auf „Auswahl installieren“ klicken.", "Se añadieron y seleccionaron {0} instalador(es). Pulsa «Instalar selección» para iniciar.");
            A("su_user_only", "Yönetici izni isteme (destekleniyorsa bu kullanıcıya kur)", "Never request admin rights (per-user if supported)",
                "Nie nach Adminrechten fragen (wenn möglich nur für mich installieren)", "No pedir permisos de administrador (instalar para mí si es compatible)");
            A("su_user_hint", "Açıkken kurulum normal kullanıcı yetkisiyle çalışır ve UAC açılmaz. Yönetici isteyen programlar kurulamaz; DaVinci Resolve gibi sistem geneline kurulan uygulamalar için yönetici onayı gerekir. Kapalıyken kurulum dosyası UAC isteyebilir. MSIX/APPX paketleri geçerli kullanıcıya kurulur.",
                "When enabled, the installer runs with your current user rights and no UAC prompt appears. Programs requiring admin rights cannot install; system-wide apps such as DaVinci Resolve need administrator approval. When disabled, an installer may request UAC. MSIX/APPX packages install for the current user.",
                "Aktiviert läuft das Setup mit den Rechten des aktuellen Benutzers; UAC erscheint nicht. Programme mit Adminbedarf lassen sich so nicht installieren. Systemweite Programme wie DaVinci Resolve benötigen eine Administratorbestätigung. Deaktiviert kann ein Setup UAC anfordern. MSIX/APPX wird für den aktuellen Benutzer installiert.",
                "Activado, el instalador usa los permisos del usuario actual y no aparece UAC. Los programas que requieren administrador no se pueden instalar así. Las aplicaciones de sistema como DaVinci Resolve necesitan aprobación de administrador. Desactivado, el instalador puede solicitar UAC. MSIX/APPX se instala para el usuario actual.");
            A("su_uac_cancelled", "Yönetici onayı verilmedi; kurulum atlandı.", "Administrator approval was cancelled; installation skipped.", "Administratorbestätigung abgebrochen; Installation übersprungen.", "Se canceló la aprobación; instalación omitida.");
            A("su_card_log", "Kayıt", "Log", "Protokoll", "Registro");
            A("su_log_start", "{0} program kurulacak", "installing {0} programs", "{0} Programme werden installiert", "se instalarán {0} programas");
            A("su_exit_confirm", "Toplu kurulum sürüyor; çıkarsan sıradaki programlar kurulmayacak. Yine de çıkılsın mı?",
                "A bulk install is running; if you exit, the remaining programs will not be installed. Exit anyway?",
                "Eine Massen-Installation läuft; beim Beenden werden die restlichen Programme nicht installiert. Trotzdem beenden?",
                "Hay una instalación en curso; si sales, no se instalarán los programas restantes. ¿Salir de todos modos?");
            A("su_err_noitems", "Dosyada \"items\" listesi bulunamadı.", "The file has no \"items\" list.", "Die Datei enthält keine \"items\"-Liste.", "El archivo no tiene una lista \"items\".");
            A("su_err_item", "{0}. öğe geçersiz (\"winget\" ya da \"file\" gerekli).", "Item {0} is invalid (needs \"winget\" or \"file\").",
                "Eintrag {0} ist ungültig (\"winget\" oder \"file\" nötig).", "El elemento {0} no es válido (requiere \"winget\" o \"file\").");
            A("su_st_waiting", "Sırada", "Queued", "Wartet", "En cola");
            A("su_st_running", "Kuruluyor...", "Installing...", "Wird installiert...", "Instalando...");
            A("su_st_installed", "✓ Kuruldu", "✓ Installed", "✓ Installiert", "✓ Instalado");
            A("su_st_installedrestart", "✓ Kuruldu (yeniden başlat)", "✓ Installed (restart)", "✓ Installiert (Neustart)", "✓ Instalado (reiniciar)");
            A("su_st_alreadyinstalled", "✓ Zaten kurulu", "✓ Already installed", "✓ Bereits installiert", "✓ Ya instalado");
            A("su_st_needsadmin", "Yönetici izni gerekiyor, atlandı", "Needs admin rights, skipped", "Adminrechte nötig, übersprungen", "Requiere administrador, omitido");
            A("su_st_notfound", "winget'te bulunamadı", "Not found in winget", "In winget nicht gefunden", "No está en winget");
            A("su_st_filemissing", "Dosya bulunamadı", "File not found", "Datei nicht gefunden", "Archivo no encontrado");
            A("su_st_inuse", "Program açık, kapatıp tekrar dene", "Program is running, close it and retry", "Programm läuft, schließen und erneut versuchen", "El programa está abierto; ciérralo y reintenta");
            A("su_st_nonetwork", "İnternet bağlantısı yok", "No internet connection", "Keine Internetverbindung", "Sin conexión a internet");
            A("su_st_failed", "Hata", "Failed", "Fehler", "Error");
            A("su_failed_user", "Kurulum mevcut kullanıcı yetkileriyle başarısız oldu ({0}). Bazı yükleyiciler yönetici onayı ister; ayrıntı için Kayıt alanına bak.", "Installer failed with current user rights ({0}). Some installers require administrator approval; check the Log for details.", "Das Setup ist mit den Rechten des aktuellen Benutzers fehlgeschlagen ({0}). Manche Installer benötigen Adminrechte; Details stehen im Protokoll.", "El instalador falló con los permisos del usuario actual ({0}). Algunos requieren administrador; consulta el registro.");
            A("su_st_timedout", "Zaman aşımı", "Timed out", "Zeitüberschreitung", "Tiempo agotado");
            A("su_st_skipped", "Durduruldu", "Stopped", "Gestoppt", "Detenido");

            // Shutdown timer
            A("sd_sub", "Süre dolunca bilgisayarı kapatır, yeniden başlatır veya uyutur.",
                "Shuts down, restarts or sleeps the PC when the time is up.",
                "Fährt den PC nach Ablauf der Zeit herunter, startet neu oder lässt ihn schlafen.",
                "Apaga, reinicia o suspende el PC cuando se acaba el tiempo.");
            A("sd_card_action", "Ne yapılsın?", "What should happen?", "Was soll passieren?", "¿Qué debe pasar?");
            A("act_shutdown", "Bilgisayarı kapat", "Shut down", "Herunterfahren", "Apagar");
            A("act_restart", "Yeniden başlat", "Restart", "Neu starten", "Reiniciar");
            A("act_sleep", "Uyku moduna al", "Sleep", "Energie sparen", "Suspender");
            A("act_hibernate", "Hazırda beklet", "Hibernate", "Ruhezustand", "Hibernar");
            A("act_lock", "Ekranı kilitle", "Lock the screen", "Bildschirm sperren", "Bloquear la pantalla");
            A("act_logoff", "Oturumu kapat", "Sign out", "Abmelden", "Cerrar sesión");
            A("sd_card_when", "Ne zaman?", "When?", "Wann?", "¿Cuándo?");
            A("sd_after", "Şu kadar süre sonra:", "After:", "Nach:", "Dentro de:");
            A("sd_at", "Şu saatte:", "At:", "Um:", "A las:");
            A("sd_quick", "Hızlı seçim:", "Quick pick:", "Schnellwahl:", "Selección rápida:");
            A("sd_force", "Açık uygulamaları zorla kapat (kaydedilmemiş işler kaybolabilir)",
                "Force-close open apps (unsaved work may be lost)",
                "Offene Apps zwangsweise schließen (Ungespeichertes kann verloren gehen)",
                "Forzar el cierre de las apps (se puede perder lo no guardado)");
            A("sd_warn", "Son 1 dakikada iptal penceresi göster", "Show a cancel window 1 minute before",
                "1 Minute vorher ein Abbruchfenster zeigen", "Mostrar una ventana para cancelar 1 minuto antes");
            A("sd_start", "Zamanlayıcıyı başlat", "Start timer", "Timer starten", "Iniciar temporizador");
            A("sd_cancel", "İptal et", "Cancel", "Abbrechen", "Cancelar");
            A("sd_idle", "Zamanlayıcı kurulu değil", "No timer set", "Kein Timer aktiv", "Sin temporizador");
            A("sd_scheduled", "{0} — saat {1}", "{0} at {1}", "{0} um {1}", "{0} a las {1}");
            A("sd_zero", "Süre sıfırdan büyük olmalı.", "The time must be greater than zero.",
                "Die Zeit muss größer als null sein.", "El tiempo debe ser mayor que cero.");
            A("sd_warn_msg", "{0} 1 dakika içinde gerçekleşecek.", "{0} will happen in less than a minute.",
                "{0} erfolgt in weniger als einer Minute.", "{0} se realizará en menos de un minuto.");
            A("sd_now", "Şimdi yap", "Do it now", "Jetzt ausführen", "Hacerlo ahora");
            A("sd_exit_confirm", "Kapatma zamanlayıcısı çalışıyor ve çıkarsan iptal olacak. Yine de çıkılsın mı?",
                "A shutdown timer is running and will be cancelled if you exit. Exit anyway?",
                "Ein Herunterfahr-Timer läuft und wird beim Beenden abgebrochen. Trotzdem beenden?",
                "Hay un temporizador activo y se cancelará si sales. ¿Salir de todos modos?");

            // Keep awake
            A("aw_sub", "Bilgisayarın uykuya geçmesini ve ekranın kapanmasını engeller.",
                "Stops the PC from going to sleep and the screen from turning off.",
                "Verhindert, dass der PC schläft und der Bildschirm ausgeht.",
                "Evita que el PC se suspenda y que la pantalla se apague.");
            A("aw_on", "AÇIK — bilgisayar uyumayacak", "ON — the PC will stay awake", "AN — der PC bleibt wach", "SÍ — el PC no se suspenderá");
            A("aw_off", "KAPALI", "OFF", "AUS", "NO");
            A("aw_until", "{0} saatine kadar", "until {0}", "bis {0}", "hasta las {0}");
            A("aw_enable", "Etkinleştir", "Turn on", "Einschalten", "Activar");
            A("aw_disable", "Kapat", "Turn off", "Ausschalten", "Desactivar");
            A("aw_card_options", "Seçenekler", "Options", "Optionen", "Opciones");
            A("aw_display", "Ekranı da açık tut", "Keep the screen on too", "Bildschirm ebenfalls anlassen", "Mantener también la pantalla encendida");
            A("aw_jiggle", "Fareyi dakikada bir 1 piksel oynat (boşta kalma süresini ölçen uygulamalar için)",
                "Nudge the mouse 1 px every minute (for apps that measure idle time)",
                "Maus jede Minute um 1 px bewegen (für Apps, die Leerlauf messen)",
                "Mover el ratón 1 px cada minuto (para apps que miden la inactividad)");
            A("aw_forever", "Ben kapatana kadar", "Until I turn it off", "Bis ich es ausschalte", "Hasta que lo desactive");
            A("aw_for", "Belirli süre (dk):", "For a while (min):", "Eine Weile (Min):", "Durante (min):");

            // Reminders
            A("rm_sub", "Belirlediğin süre sonunda ekranda bir bildirim gösterir.",
                "Shows a notification on screen after the time you set.",
                "Zeigt nach der eingestellten Zeit eine Benachrichtigung an.",
                "Muestra un aviso en pantalla tras el tiempo que indiques.");
            A("rm_card_new", "Yeni hatırlatıcı", "New reminder", "Neue Erinnerung", "Nuevo recordatorio");
            A("rm_message", "Mesaj:", "Message:", "Nachricht:", "Mensaje:");
            A("rm_default", "Mola zamanı! Biraz kalk ve esne.", "Time for a break! Stand up and stretch.",
                "Zeit für eine Pause! Steh auf und streck dich.", "¡Hora de un descanso! Levántate y estírate.");
            A("rm_after", "Kaç dakika sonra:", "In (minutes):", "In (Minuten):", "Dentro de (min):");
            A("rm_repeat", "Tekrarla", "Repeat", "Wiederholen", "Repetir");
            A("rm_sound", "Sesli uyar", "Play a sound", "Ton abspielen", "Reproducir sonido");
            A("rm_add", "Ekle", "Add", "Hinzufügen", "Añadir");
            A("rm_card_list", "Aktif hatırlatıcılar", "Active reminders", "Aktive Erinnerungen", "Recordatorios activos");
            A("rm_remove", "Seçileni sil", "Remove selected", "Auswahl entfernen", "Eliminar seleccionado");
            A("rm_col_msg", "Mesaj", "Message", "Nachricht", "Mensaje");
            A("rm_col_next", "Sıradaki", "Next", "Nächste", "Próximo");
            A("rm_col_repeat", "Tekrar", "Repeat", "Wiederholung", "Repetición");
            A("rm_every", "her {0} dk", "every {0} min", "alle {0} Min", "cada {0} min");
            A("rm_once", "bir kez", "once", "einmal", "una vez");
            A("rm_title", "Hatırlatıcı", "Reminder", "Erinnerung", "Recordatorio");
            A("rm_close", "Tamam", "OK", "OK", "Vale");

            // Settings
            A("st_sub", "Dil, görünüm, başlangıç ve kurulum.", "Language, appearance, startup and installation.",
                "Sprache, Aussehen, Autostart und Installation.", "Idioma, apariencia, inicio e instalación.");
            A("st_card_general", "Genel", "General", "Allgemein", "General");
            A("st_language", "Dil:", "Language:", "Sprache:", "Idioma:");
            A("st_theme", "Tema:", "Theme:", "Design:", "Tema:");
            A("th_dark", "Koyu", "Dark", "Dunkel", "Oscuro");
            A("th_light", "Açık", "Light", "Hell", "Claro");
            A("st_ontop", "Pencere her zaman üstte", "Keep the window on top", "Fenster immer im Vordergrund", "Ventana siempre visible");
            A("st_tray", "Kapatınca sistem tepsisinde çalışmaya devam et", "Keep running in the system tray when closed",
                "Beim Schließen im Infobereich weiterlaufen", "Seguir en la bandeja del sistema al cerrar");
            A("st_autostart", "Windows açılınca başlat (tepside)", "Start with Windows (in the tray)",
                "Mit Windows starten (im Infobereich)", "Iniciar con Windows (en la bandeja)");
            A("st_hotkeys", "Kısayollar: F6 = başlat/durdur · F8 = konumu kaydet. Tuş doluysa Ctrl+Alt ile otomatik denenir.",
                "Hotkeys: F6 = start/stop · F8 = save position. If a key is busy, Ctrl+Alt is tried automatically.",
                "Tasten: F6 = Start/Stopp · F8 = Position speichern. Bei Belegung wird automatisch Ctrl+Alt versucht.",
                "Atajos: F6 = iniciar/detener · F8 = guardar posición. Si están ocupadas, se prueba Ctrl+Alt automáticamente.");
            A("st_card_install", "Kurulum (yönetici izni gerekmez)", "Installation (no admin rights needed)",
                "Installation (keine Administratorrechte nötig)", "Instalación (sin permisos de administrador)");
            A("uac_setup_card", "Yönetici kısayolu", "Administrator shortcut", "Administratorkürzel", "Acceso de administrador");
            A("uac_setup_button", "UAC Sormadan Çalıştırma Kısayolu Oluştur (Tek Seferlik Kurulum)", "Create Shortcut to Run Without UAC Prompt (One-Time Setup)", "Verknüpfung ohne UAC-Abfrage erstellen (einmalige Einrichtung)", "Crear acceso directo sin aviso UAC (configuración única)");
            A("uac_setup_desc", "Bir kez yönetici onayı vererek bu uygulama için en yüksek ayrıcalıklı, yalnızca oturum açmış kullanıcıda çalışacak bir görev oluşturur ve masaüstüne görev kısayolu ekler. Uygulamayı başka konuma taşırsan kurulumu tekrarla.",
                "After one administrator approval, creates a highest-privilege task for this app, available only while you are signed in, and adds a desktop shortcut. Repeat setup if you move the app.",
                "Nach einmaliger Administratorbestätigung wird eine Aufgabe mit höchsten Rechten erstellt, die nur während deiner Anmeldung verfügbar ist, und eine Desktopverknüpfung angelegt. Nach dem Verschieben erneut einrichten.",
                "Tras una confirmación de administrador, crea una tarea con privilegios máximos disponible solo durante tu sesión e incluye un acceso directo en el escritorio. Repite la configuración si mueves la aplicación.");
            A("uac_setup_ok", "Görev Zamanlayıcı kaydı ve masaüstü kısayolu oluşturuldu. Bundan sonra uygulamayı masaüstündeki OtomasyonAraci kısayoluyla açabilirsin.",
                "The Task Scheduler entry and desktop shortcut were created. Use the OtomasyonAraci shortcut on your desktop to open the app from now on.",
                "Der Taskplanereintrag und die Desktopverknüpfung wurden erstellt. Öffne die App künftig über die Desktopverknüpfung OtomasyonAraci.",
                "Se crearon la tarea y el acceso directo. A partir de ahora, abre la aplicación con el acceso directo OtomasyonAraci del escritorio.");
            A("uac_setup_fail", "Kısayol oluşturulamadı: {0}", "Could not create the shortcut: {0}", "Die Verknüpfung konnte nicht erstellt werden: {0}", "No se pudo crear el acceso directo: {0}");
            A("uac_setup_not_admin", "Kurulum yönetici yetkisiyle başlatılmadı.", "Setup was not started with administrator rights.", "Die Einrichtung wurde nicht mit Administratorrechten gestartet.", "La configuración no se inició con permisos de administrador.");
            A("st_install_desc", "Companian'ı yalnızca senin kullanıcı hesabına kurar: %LOCALAPPDATA%\\Programs\\Companian klasörüne kopyalar, Başlat menüsüne kısayol ekler ve Yüklü uygulamalar listesine kaydeder. Her şey kendi profilinde olduğu için UAC izni sorulmaz. İstersen kurmadan, exe'yi doğrudan çalıştırarak taşınabilir şekilde de kullanabilirsin.",
                "Installs Companian for your user account only: copies it to %LOCALAPPDATA%\\Programs\\Companian, adds a Start menu shortcut and registers it under Installed apps. Everything stays in your own profile, so Windows never shows a UAC prompt. You can also skip installing and just run the exe as a portable app.",
                "Installiert Companian nur für dein Benutzerkonto: kopiert es nach %LOCALAPPDATA%\\Programs\\Companian, legt eine Startmenü-Verknüpfung an und trägt es unter Installierte Apps ein. Alles bleibt in deinem Profil, daher erscheint keine UAC-Abfrage. Du kannst die exe auch ohne Installation portabel nutzen.",
                "Instala Companian solo para tu cuenta: lo copia en %LOCALAPPDATA%\\Programs\\Companian, añade un acceso en el menú Inicio y lo registra en Aplicaciones instaladas. Todo queda en tu perfil, así que Windows no muestra el aviso de UAC. También puedes usar el exe directamente, en modo portátil.");
            A("st_desktop", "Masaüstüne kısayol ekle", "Add a desktop shortcut", "Desktop-Verknüpfung anlegen", "Crear acceso directo en el escritorio");
            A("st_install", "Bu kullanıcı için kur", "Install for this user", "Für diesen Benutzer installieren", "Instalar para este usuario");
            A("st_reinstall", "Kurulumu güncelle", "Update installation", "Installation aktualisieren", "Actualizar instalación");
            A("st_uninstall", "Kaldır", "Uninstall", "Deinstallieren", "Desinstalar");
            A("st_installed", "Kurulu: {0}", "Installed in: {0}", "Installiert in: {0}", "Instalado en: {0}");
            A("st_portable", "Kurulu değil, taşınabilir modda çalışıyor.", "Not installed, running as a portable app.",
                "Nicht installiert, läuft portabel.", "No instalado, se ejecuta en modo portátil.");
            A("st_install_ok", "Kurulum tamamlandı. Kurulan kopya şimdi açılsın mı?", "Installed. Open the installed copy now?",
                "Installiert. Installierte Version jetzt öffnen?", "Instalado. ¿Abrir ahora la copia instalada?");
            A("st_install_done", "Kurulum güncellendi.", "Installation updated.", "Installation aktualisiert.", "Instalación actualizada.");
            A("st_uninstall_confirm", "Companian bu kullanıcıdan kaldırılsın mı? Ayarlar da silinecek.",
                "Remove Companian for this user? Your settings will be deleted too.",
                "Companian für diesen Benutzer entfernen? Die Einstellungen werden ebenfalls gelöscht.",
                "¿Quitar Companian para este usuario? También se borrarán los ajustes.");
            A("st_uninstall_ok", "Companian kaldırıldı.", "Companian was uninstalled.", "Companian wurde deinstalliert.", "Companian se ha desinstalado.");
            A("st_card_about", "Hakkında", "About", "Über", "Acerca de");
            A("st_about", "Companian v{0} · Açık kaynak, MIT lisansı", "Companian v{0} · Open source, MIT license",
                "Companian v{0} · Open Source, MIT-Lizenz", "Companian v{0} · Código abierto, licencia MIT");
            A("st_github", "GitHub sayfasını aç", "Open the GitHub page", "GitHub-Seite öffnen", "Abrir la página de GitHub");

            // Local File Drop (100% local, zero third-party servers)
            A("dr_sub", "iPhone, Android, Samsung, Huawei, Xiaomi ve bilgisayarlar arasında %100 yerel ve doğrudan dosya gönderip alın.",
                "Send and receive files directly between iPhone, Android, Samsung, Huawei, Xiaomi and PCs — 100% local.",
                "Dateien direkt zwischen iPhone, Android, Samsung, Huawei, Xiaomi und PCs senden und empfangen — 100 % lokal.",
                "Envía y recibe archivos directamente entre iPhone, Android, Samsung, Huawei, Xiaomi y PC: 100 % local.");
            A("dr_privacy_note", "%100 yerel doğrudan aktarım · Dosyalarınız internete veya üçüncü parti sunuculara gönderilmez.",
                "100% local direct transfer · Your files never leave your device or touch third-party servers.",
                "100 % lokale Direktübertragung · Deine Dateien verlassen niemals dein lokales Netzwerk.",
                "Transferencia directa 100 % local · Tus archivos nunca salen de tu red ni pasan por terceros.");
            A("dr_status_off", "Paylaşım kapalı", "Sharing is off", "Freigabe ist aus", "Compartir desactivado");
            A("dr_status_ready", "Hazır · {0}", "Ready · {0}", "Bereit · {0}", "Listo · {0}");
            A("dr_status_sending", "Gönderiliyor: {0} ({1}%)", "Sending: {0} ({1}%)", "Senden: {0} ({1}%)", "Enviando: {0} ({1}%)");
            A("dr_status_receiving", "Alınıyor: {0} ({1}%)", "Receiving: {0} ({1}%)", "Empfangen: {0} ({1}%)", "Recibiendo: {0} ({1}%)");
            A("dr_cancel_transfer", "Aktarımı iptal et", "Cancel transfer", "Übertragung abbrechen", "Cancelar transferencia");
            A("dr_vis_label", "Görünürlük:", "Visibility:", "Sichtbarkeit:", "Visibilidad:");
            A("dr_vis_off", "Kapalı (kimse göremez)", "Off (hidden)", "Aus (verborgen)", "Desactivado (oculto)");
            A("dr_vis_everyone", "Herkese açık (aynı ağ / Hotspot)", "Everyone (local network / Hotspot)", "Alle (lokales Netz / Hotspot)", "Todos (red local / Hotspot)");
            A("dr_vis_contacts", "Sadece izinli kişiler", "Trusted contacts only", "Nur vertrauenswürdige Kontakte", "Solo contactos de confianza");
            A("dr_card_hotspot", "Doğrudan Bağlantı — Windows Hotspot (Farklı ağdaki cihazlar için)",
                "Direct Link — Windows Hotspot (for devices on another network)",
                "Direktverbindung — Windows-Hotspot (für Geräte in anderem Netz)",
                "Conexión directa — Zona Wi-Fi de Windows (otra red)");
            A("dr_hotspot_desc", "Telefon ve bilgisayar aynı Wi-Fi ağında değilse tek tıkla Windows'un yerleşik Hotspot'unu açın ve Wi-Fi QR kodunu telefon kamerasıyla okutun. İnternet veya yönlendirici gerekmez.",
                "If your phone and PC are not on the same Wi-Fi, turn on Windows Mobile Hotspot and scan the Wi-Fi QR code with your phone camera. No router or third-party app required.",
                "Wenn Smartphone und PC nicht im selben WLAN sind, starte den Windows-Hotspot und scanne den WLAN-QR-Code mit der Kamera.",
                "Si el móvil y el PC no están en la misma Wi-Fi, activa la zona Wi-Fi de Windows y escanea el QR Wi-Fi con la cámara.");
            A("dr_hotspot_on", "Hotspot açık", "Hotspot on", "Hotspot an", "Hotspot activo");
            A("dr_hotspot_off", "Hotspot kapalı", "Hotspot off", "Hotspot aus", "Hotspot inactivo");
            A("dr_hotspot_busy", "İşleniyor...", "Working...", "Wird umgeschaltet...", "Procesando...");
            A("dr_hotspot_start", "Hotspot'u başlat", "Start Hotspot", "Hotspot starten", "Iniciar Hotspot");
            A("dr_hotspot_stop", "Hotspot'u durdur", "Stop Hotspot", "Hotspot stoppen", "Detener Hotspot");
            A("dr_hotspot_settings", "Windows ayarları", "Windows settings", "Windows-Einstellungen", "Ajustes de Windows");
            A("dr_hotspot_wifi_qr", "1) Wi-Fi'ye bağlanmak için kamerayla okut:", "1) Scan with camera to join Wi-Fi:",
                "1) Mit Kamera scannen, um WLAN beizutreten:", "1) Escanea con la cámara para unirte al Wi-Fi:");
            A("dr_hotspot_creds", "Ağ adı: {0}  ·  Şifre: {1}", "Network: {0}  ·  Password: {1}",
                "Netzwerk: {0}  ·  Passwort: {1}", "Red: {0}  ·  Contraseña: {1}");
            A("dr_hotspot_err", "Hotspot kontrol edilemedi: {0}", "Could not control Hotspot: {0}",
                "Hotspot konnte nicht gesteuert werden: {0}", "No se pudo controlar el Hotspot: {0}");
            A("dr_card_web", "Anında Web Paylaşımı & QR Kod (Uygulamasız)",
                "Instant Web Drop & QR Code (No App Needed)",
                "Sofortige Web-Freigabe & QR-Code (ohne App)",
                "Envío web instantáneo y código QR (sin app)");
            A("dr_web_hint", "iPhone, Android, Samsung, Huawei veya Xiaomi kamerasıyla QR kodu okutun ya da adresi tarayıcıda açın. Hiçbir uygulama kurmadan dosya gönderip alabilirsiniz.",
                "Scan the QR code with any iPhone, Android, Samsung, Huawei or Xiaomi camera, or open the address in a browser. Send and receive without installing any app.",
                "Scanne den QR-Code mit iPhone, Android, Samsung, Huawei oder Xiaomi oder öffne die Adresse im Browser — ganz ohne App-Installation.",
                "Escanea el código QR con iPhone, Android, Samsung, Huawei o Xiaomi, o abre la dirección en el navegador sin instalar nada.");
            A("dr_adapter", "Ağ adresi:", "Network IP:", "Netzwerk-IP:", "IP de red:");
            A("dr_copy_url", "Adresi kopyala", "Copy URL", "URL kopieren", "Copiar URL");
            A("dr_copied", "Kopyalandı", "Copied", "Kopiert", "Copiado");
            A("dr_shared_files", "Telefona indirilebilir dosyalar:", "Files shared for download:",
                "Zum Download freigegebene Dateien:", "Archivos compartidos para descarga:");
            A("dr_shared_empty", "Henüz paylaşılan dosya yok. Dosya ekleyin veya bu sayfaya sürükleyip bırakın.",
                "No files shared yet. Add files or drag and drop them onto this page.",
                "Noch keine Dateien freigegeben. Dateien hinzufügen oder hierher ziehen.",
                "Aún no hay archivos compartidos. Añade o arrastra archivos a esta página.");
            A("dr_share_add", "Paylaşılan dosya ekle...", "Share files...", "Dateien freigeben...", "Compartir archivos...");
            A("dr_share_clear", "Listeyi temizle", "Clear shared", "Liste leeren", "Vaciar compartidos");
            A("dr_drop_hint", "İpucu: Bir dosyayı bu sayfaya sürükleyip bırakırsanız seçili cihaza gönderilir; cihaz seçili değilse indirme listesine eklenir.",
                "Tip: drag files onto this page to send to the selected device, or share them for QR download if none is selected.",
                "Tipp: Dateien hierher ziehen, um sie an das gewählte Gerät zu senden oder per QR freizugeben.",
                "Consejo: arrastra archivos aquí para enviarlos al dispositivo elegido o compartirlos por QR.");
            A("dr_card_nearby", "Yakındaki cihazlar (otomatik keşif)", "Nearby devices (auto discovery)",
                "Geräte in der Nähe (automatisch)", "Dispositivos cercanos (automático)");
            A("dr_scan", "Yenile / Tara", "Scan / Refresh", "Suchen / Aktualisieren", "Buscar / Actualizar");
            A("dr_send_files", "Seçili cihaza gönder...", "Send to selected...", "An Auswahl senden...", "Enviar al seleccionado...");
            A("dr_send_manual", "IP ile gönder...", "Send by IP...", "Per IP senden...", "Enviar por IP...");
            A("dr_manual_prompt", "Hedef cihazın IP adresini girin (isteğe bağlı :port):", "Enter target IP address (optional :port):",
                "Ziel-IP-Adresse eingeben (optional :Port):", "Introduce la IP de destino (opcional :puerto):");
            A("dr_col_device", "Cihaz adı", "Device", "Gerät", "Dispositivo");
            A("dr_col_model", "Model / Sistem", "Model / OS", "Modell / System", "Modelo / SO");
            A("dr_col_ip", "IP adresi", "IP address", "IP-Adresse", "Dirección IP");
            A("dr_col_trust", "Güven", "Trust", "Vertrauen", "Confianza");
            A("dr_trusted", "✓ İzinli kişi", "✓ Trusted", "✓ Vertraut", "✓ De confianza");
            A("dr_unknown", "Yeni cihaz", "New device", "Neues Gerät", "Nuevo");
            A("dr_card_privacy", "Özelleştirme ve gizlilik", "Customization & privacy",
                "Anpassung & Datenschutz", "Personalización y privacidad");
            A("dr_name", "Cihaz adım:", "Device name:", "Gerätename:", "Nombre del equipo:");
            A("dr_apply", "Uygula", "Apply", "Übernehmen", "Aplicar");
            A("dr_approve_label", "Gelen dosya onayı:", "Incoming approval:", "Empfangsbestätigung:", "Aprobación entrante:");
            A("dr_approve_ask", "Her zaman onay sor", "Always ask before saving", "Immer nachfragen", "Preguntar siempre");
            A("dr_approve_contacts", "İzinli kişilerden otomatik kabul et", "Auto-accept from trusted contacts",
                "Von vertrauten Kontakten automatisch annehmen", "Aceptar automáticamente de contactos");
            A("dr_approve_auto", "Herkesten otomatik kabul et", "Auto-accept from everyone",
                "Von allen automatisch annehmen", "Aceptar automáticamente de todos");
            A("dr_pin", "PIN kodu (isteğe bağlı):", "PIN code (optional):", "PIN-Code (optional):", "Código PIN (opcional):");
            A("dr_pin_hint", "Boş bırakırsanız PIN sorulmaz. En fazla 8 karakter.", "Leave blank for no PIN. Up to 8 characters.",
                "Leer lassen für keine PIN. Bis zu 8 Zeichen.", "Déjalo vacío para no pedir PIN. Máximo 8 caracteres.");
            A("dr_lan_discovery", "Yerel ağda diğer cihazlara otomatik görün (LocalSend v2 uyumlu)",
                "Auto-discover on local network (LocalSend v2 compatible)",
                "Im lokalen Netz automatisch sichtbar sein (LocalSend v2)",
                "Descubrimiento automático en red local (compatible LocalSend v2)");
            A("dr_folder", "Kayıt klasörü:", "Save folder:", "Speicherordner:", "Carpeta de destino:");
            A("dr_browse", "Gözat...", "Browse...", "Durchsuchen...", "Examinar...");
            A("dr_open_folder", "Klasörü aç", "Open folder", "Ordner öffnen", "Abrir carpeta");
            A("dr_card_contacts", "İzinli kişiler (güvenilir cihazlar)", "Trusted contacts (allowed devices)",
                "Vertraute Kontakte (erlaubte Geräte)", "Contactos de confianza (permitidos)");
            A("dr_contact_name", "Kişi / cihaz adı:", "Contact / device name:", "Kontakt- / Gerätename:", "Nombre / dispositivo:");
            A("dr_contact_add", "Ekle", "Add", "Hinzufügen", "Añadir");
            A("dr_contact_trust", "Seçili cihazı güvenilir yap", "Trust selected device",
                "Auswahl als vertraut speichern", "Confiar en seleccionado");
            A("dr_contact_remove", "Sil", "Remove", "Entfernen", "Eliminar");
            A("dr_col_contact_id", "Kimlik / Parmak izi", "Identity / Fingerprint", "Kennung / Fingerabdruck", "Identidad / Huella");
            A("dr_contact_hint", "“Sadece izinli kişiler” modundayken yalnızca bu listedeki ad veya cihaz kimliğine sahip göndericiler dosya gönderebilir.",
                "When set to “Trusted contacts only”, only senders matching a name or device fingerprint in this list can send files.",
                "Im Modus „Nur vertraute Kontakte“ dürfen nur Sender aus dieser Liste Dateien übertragen.",
                "En el modo «Solo contactos de confianza», solo quienes estén en esta lista pueden enviar archivos.");
            A("dr_card_activity", "Aktarım kaydı", "Activity log", "Aktivitätsprotokoll", "Registro de actividad");
            A("dr_incoming_title", "Gelen dosya isteği", "Incoming file request", "Eingehende Dateiübertragung", "Solicitud de archivo");
            A("dr_incoming_msg", "{0} ({1}) size dosya göndermek istiyor:", "{0} ({1}) wants to send you files:",
                "{0} ({1}) möchte Dateien senden:", "{0} ({1}) quiere enviarte archivos:");
            A("dr_incoming_files", "{0} dosya · toplam {1}", "{0} file(s) · total {1}",
                "{0} Datei(en) · gesamt {1}", "{0} archivo(s) · total {1}");
            A("dr_accept", "Kabul et", "Accept", "Annehmen", "Aceptar");
            A("dr_accept_trust", "Kabul et ve güvenilir yap", "Accept & trust", "Annehmen & vertrauen", "Aceptar y confiar");
            A("dr_decline", "Reddet", "Decline", "Ablehnen", "Rechazar");
            A("dr_err_port", "Yerel paylaşım sunucusu başlatılamadı: {0}", "Could not start local drop server: {0}",
                "Lokaler Freigabeserver konnte nicht gestartet werden: {0}", "No se pudo iniciar el servidor local: {0}");
            A("dr_sent_ok", "Gönderildi ({0} dosya) → {1}", "Sent ({0} file(s)) → {1}",
                "Gesendet ({0} Datei(en)) → {1}", "Enviado ({0} archivo(s)) → {1}");
            A("dr_recv_ok", "Alındı: {0} ({1}) ← {2}", "Received: {0} ({1}) ← {2}",
                "Empfangen: {0} ({1}) ← {2}", "Recibido: {0} ({1}) ← {2}");
            A("dr_rejected", "Reddedildi: {0}", "Declined: {0}", "Abgelehnt: {0}", "Rechazado: {0}");
            A("dr_cancelled", "Aktarım iptal edildi.", "Transfer cancelled.", "Übertragung abgebrochen.", "Transferencia cancelada.");
            A("dr_blocked_contact", "Engellendi (izinli kişi değil): {0} ({1})", "Blocked (not in trusted contacts): {0} ({1})",
                "Blockiert (kein vertrauter Kontakt): {0} ({1})", "Bloqueado (no es contacto): {0} ({1})");
            A("dr_blocked_pin", "Engellendi (hatalı PIN): {0}", "Blocked (invalid PIN): {0}",
                "Blockiert (falsche PIN): {0}", "Bloqueado (PIN incorrecto): {0}");
            A("dr_blocked_rate", "Çok fazla hatalı PIN denemesi (60 sn kilit): {0}",
                "Too many wrong PIN attempts (locked 60 s): {0}",
                "Zu viele falsche PIN-Versuche (60 s gesperrt): {0}",
                "Demasiados intentos de PIN (bloqueado 60 s): {0}");
            A("dr_rotate_key", "QR yenile (yeni anahtar)", "Rotate QR key", "QR-Schlüssel erneuern", "Renovar clave QR");
            A("dr_hotspot_no_profile", "Aktif internet bağlantısı profili olmadığı için Windows Hotspot açılamıyor. Ağ ayarlarından açabilirsiniz.",
                "Windows Mobile Hotspot requires an active network connection profile. You can also open Windows Settings.",
                "Windows-Hotspot benötigt ein aktives Netzwerkprofil. Öffne ggf. die Windows-Einstellungen.",
                "La zona Wi-Fi de Windows requiere una conexión activa. También puedes abrir los ajustes de Windows.");
            A("dr_card_text", "Metin ve pano paylaşımı", "Text & clipboard sharing",
                "Text- & Zwischenablage-Freigabe", "Compartir texto y portapapeles");
            A("dr_text_hint", "Kısa metin veya bağlantıları Web Drop sayfasında paylaşabilir ya da seçili cihaza gönderebilirsiniz.",
                "Share short text or links on Web Drop, or send them directly to a selected device.",
                "Teile kurze Texte oder Links über Web Drop oder sende sie direkt an ein Gerät.",
                "Comparte texto o enlaces en Web Drop o envíalos directamente al dispositivo seleccionado.");
            A("dr_text_share", "Web'de paylaş", "Share on Web", "Im Web teilen", "Compartir en Web");
            A("dr_text_paste", "Panodan yapıştır", "Paste clipboard", "Aus Zwischenablage", "Pegar portapapeles");
            A("dr_text_send_peer", "Seçili cihaza gönder", "Send to device", "An Gerät senden", "Enviar al dispositivo");
            A("dr_text_copy_last", "Son metni kopyala", "Copy received", "Empfangenen kopieren", "Copiar recibido");
            A("dr_text_received", "Metin alındı ({0}): {1}", "Text received ({0}): {1}",
                "Text empfangen ({0}): {1}", "Texto recibido ({0}): {1}");
            A("dr_web_send_files", "Dosya Gönder", "Send Files", "Dateien senden", "Enviar archivos");
            A("dr_web_pick_btn", "Dosya Seç ve Gönder", "Choose & Send Files", "Dateien wählen & senden", "Elegir y enviar");
            A("dr_web_download", "Bilgisayardan İndir", "Download from PC", "Vom PC herunterladen", "Descargar del PC");
            A("dr_web_download_zip", "Tümünü İndir (.zip)", "Download All (.zip)", "Alle laden (.zip)", "Descargar todo (.zip)");
            A("dr_web_text_title", "Metin / Bağlantı Paylaş", "Share Text / Link", "Text / Link teilen", "Compartir texto / enlace");
            A("dr_web_send_text", "Metni Gönder", "Send Text", "Text senden", "Enviar texto");
            A("dr_web_copy", "Kopyala", "Copy", "Kopieren", "Copiar");
            A("dr_web_unlock", "Doğrula / Yenile", "Verify / Refresh", "Prüfen / Aktualisieren", "Verificar / Actualizar");

            // Badges & shell footer
            A("bdg_ready", "HAZIR", "READY", "BEREIT", "LISTO");
            A("bdg_active", "AKTİF", "ACTIVE", "AKTIV", "ACTIVO");
            A("bdg_error", "HATA", "ERROR", "FEHLER", "ERROR");
            A("bdg_armed", "KURULU", "ARMED", "AKTIV", "ARMADO");
            A("bdg_idle", "BOŞTA", "IDLE", "BEREIT", "INACTIVO");
            A("bdg_on", "AÇIK", "ON", "AN", "SÍ");
            A("bdg_off", "KAPALI", "OFF", "AUS", "NO");
            A("bdg_starting", "BAŞLIYOR", "STARTING", "STARTET", "INICIANDO");
            A("nav_footer", "%100 Yerel · Windows", "100% Local · Windows", "100 % Lokal · Windows", "100 % Local · Windows");

            // Security warnings
            A("uac_lpe_warn", "Uyarı: Companian kullanıcı tarafından yazılabilir bir klasörde bulunuyor:\n{0}\n\nYönetici görev kısayolu oluşturursanız, bu bilgisayara bulaşan normal yetkili bir yazılım exe dosyasını değiştirip UAC onayı olmadan yönetici yetkisi alabilir.\n\nDaha güvenli kullanım için Program Files altına taşımanız önerilir. Yine de devam edilsin mi?",
                "Warning: Companian is located in a user-writable folder:\n{0}\n\nAn elevated scheduled task pointing here could allow non-admin malware to replace the executable and gain administrator rights without a UAC prompt.\n\nMoving the app under Program Files is recommended. Continue anyway?",
                "Warnung: Companian liegt in einem für Benutzer beschreibbaren Ordner:\n{0}\n\nEine Aufgabe mit höchsten Rechten könnte hier von Schadsoftware zur Rechteausweitung missbraucht werden.\n\nTrotzdem fortfahren?",
                "Aviso: Companian está en una carpeta escribible por el usuario:\n{0}\n\nUna tarea elevada aquí podría permitir que software malicioso reemplace el ejecutable y obtenga privilegios de administrador.\n\n¿Continuar de todos modos?");
            A("su_import_files_warn", "Bu kurulum listesi {0} adet yerel kurulum dosyası (.exe/.msi/.msix) içeriyor:\n{1}\n\nYalnızca güvendiğiniz kaynaklardan gelen listeleri yükleyin. Devam edilsin mi?",
                "This install list includes {0} local installer file(s):\n{1}\n\nOnly import lists from sources you trust. Continue?",
                "Diese Installationsliste enthält {0} lokale Setup-Datei(en):\n{1}\n\nNur Listen aus vertrauenswürdigen Quellen laden. Fortfahren?",
                "Esta lista incluye {0} archivo(s) instalador(es) local(es):\n{1}\n\nImporta solo listas de confianza. ¿Continuar?");

            // Clicker upgrades
            A("clk_jitter", "Rastgele sapma (±ms):", "Random jitter (±ms):", "Zufällige Abweichung (±ms):", "Variación aleatoria (±ms):");
            A("clk_input_mode", "Mod:", "Mode:", "Modus:", "Modo:");
            A("clk_mode_mouse", "Fare tıklaması", "Mouse click", "Mausklick", "Clic de ratón");
            A("clk_mode_key", "Klavye tuşu", "Keyboard key", "Tastendruck", "Tecla del teclado");
            A("clk_key_label", "Tuş:", "Key:", "Taste:", "Tecla:");

            // Settings upgrades
            A("st_hk_start", "Başlat/Durdur:", "Start/Stop:", "Start/Stopp:", "Iniciar/Detener:");
            A("st_hk_capture", "Konum yakala:", "Pick cursor:", "Position:", "Capturar:");
            A("st_check_update", "Güncellemeleri denetle", "Check for updates", "Nach Updates suchen", "Buscar actualizaciones");
            A("st_update_checking", "Denetleniyor...", "Checking...", "Prüfe...", "Comprobando...");
            A("st_update_latest", "Güncelsiniz (v{0}).", "You are up to date (v{0}).", "Aktuell (v{0}).", "Estás actualizado (v{0}).");
            A("st_update_avail", "Yeni sürüm var: {0}\nİndirme sayfası açılsın mı?",
                "New version available: {0}\nOpen the releases page?",
                "Neue Version verfügbar: {0}\nDownload-Seite öffnen?",
                "Nueva versión disponible: {0}\n¿Abrir la página de descargas?");
            A("st_update_err", "Güncelleme denetlenemedi: {0}", "Could not check for updates: {0}",
                "Updateprüfung fehlgeschlagen: {0}", "No se pudo comprobar: {0}");

            // French translations for the main navigation, clicker workflow, drop page and common settings.
            AF("nav_clicker", "Clic automatique"); AF("nav_shutdown", "Minuterie d’arrêt"); AF("nav_awake", "Garder actif");
            AF("nav_reminder", "Rappels"); AF("nav_setup", "Installation groupée"); AF("nav_drop", "AirDrop / Partage"); AF("nav_settings", "Paramètres");
            AF("clk_window_selected", "Fenêtre cible : {0} (+{1}, +{2})");
            AF("clk_window_none", "Aucune fenêtre cible sélectionnée.");
            AF("clk_jitter", "Variation (±ms) :"); AF("clk_input_mode", "Mode :");
            AF("clk_mode_mouse", "Clic souris"); AF("clk_mode_key", "Touche clavier"); AF("clk_key_label", "Touche :");
            AF("bdg_ready", "PRÊT"); AF("bdg_active", "ACTIF"); AF("bdg_error", "ERREUR");
            AF("bdg_armed", "ARMÉ"); AF("bdg_idle", "INACTIF"); AF("bdg_on", "ACTIVÉ");
            AF("bdg_off", "DÉSACTIVÉ"); AF("bdg_starting", "DÉMARRAGE"); AF("nav_footer", "100 % Local · Windows");
            AF("dr_sub", "Envoyez et recevez des fichiers directement entre iPhone, Android, Samsung, Huawei, Xiaomi et PC — 100 % local.");
            AF("dr_privacy_note", "Transfert direct 100 % local · Vos fichiers ne passent par aucun serveur tiers.");
            AF("dr_status_off", "Partage désactivé"); AF("dr_status_ready", "Prêt · {0}");
            AF("dr_vis_label", "Visibilité :"); AF("dr_vis_off", "Désactivé (masqué)");
            AF("dr_vis_everyone", "Tout le monde (réseau local / Hotspot)"); AF("dr_vis_contacts", "Contacts de confiance uniquement");
            AF("dr_card_hotspot", "Connexion directe — Point d’accès Windows");
            AF("dr_hotspot_on", "Hotspot actif"); AF("dr_hotspot_off", "Hotspot inactif");
            AF("dr_hotspot_start", "Activer le Hotspot"); AF("dr_hotspot_stop", "Arrêter le Hotspot");
            AF("dr_rotate_key", "Renouveler QR"); AF("dr_card_text", "Partage de texte et presse-papiers");
            AF("dr_web_send_files", "Envoyer des fichiers"); AF("dr_web_pick_btn", "Choisir et envoyer");
            AF("dr_web_download", "Télécharger depuis le PC"); AF("dr_web_download_zip", "Tout télécharger (.zip)");
            AF("dr_web_text_title", "Partager un texte / lien"); AF("dr_web_send_text", "Envoyer le texte");
            AF("dr_web_copy", "Copier"); AF("dr_web_unlock", "Vérifier / Actualiser");
            AF("dr_card_web", "Partage Web instantané & Code QR"); AF("dr_card_nearby", "Appareils à proximité");
            AF("dr_card_privacy", "Personnalisation et confidentialité"); AF("dr_card_contacts", "Contacts de confiance");
            AF("dr_card_activity", "Journal d’activité");
            AF("sd_sub", "Éteint, redémarre ou met le PC en veille à la fin du délai.");
            AF("sd_start", "Démarrer le minuteur"); AF("sd_cancel", "Annuler"); AF("sd_idle", "Aucun minuteur actif");
            AF("aw_sub", "Empêche le PC et l’écran de se mettre en veille.");
            AF("aw_enable", "Activer"); AF("aw_disable", "Désactiver");
            AF("rm_sub", "Affiche une notification après le délai choisi.");
            AF("rm_add", "Ajouter"); AF("rm_remove", "Supprimer");
            AF("su_start", "Installer la sélection"); AF("su_stop", "Arrêter");
            AF("st_hk_start", "Démarrer/Arrêter :"); AF("st_hk_capture", "Position :");
            AF("st_check_update", "Vérifier les mises à jour");
            AF("tr_show", "Afficher"); AF("tr_exit", "Quitter");
            AF("err", "Erreur");
            AF("clk_sub", "Clique automatiquement à l’endroit choisi, à la vitesse et au nombre souhaités.");
            AF("clk_card_pos", "Position du clic"); AF("clk_pos_cursor", "Position actuelle du curseur");
            AF("clk_pos_fixed", "Position fixe :"); AF("clk_pos_window", "Suivre une position dans une fenêtre");
            AF("clk_window_pick", "Choisir une cible dans la fenêtre (3 s)"); AF("clk_window_invalid", "Fenêtre cible introuvable. Choisissez à nouveau.");
            AF("clk_window_hint", "Cliquez sur le bouton puis pointez un endroit dans la fenêtre en 3 secondes. La cible suit la fenêtre et reste sélectionnée jusqu’à la fermeture de Companian.");
            AF("clk_input_fail", "Windows n’a pas pu envoyer le clic. Si l’application cible est lancée en tant qu’administrateur, lancez aussi Companian en tant qu’administrateur.");
            AF("clk_pick", "Choisir la position (3 s)"); AF("clk_picking", "Placez le curseur sur la cible : {0}…");
            AF("clk_pick_hint", "Astuce : appuyez sur F8 pour enregistrer immédiatement la position du curseur.");
            AF("clk_live", "Curseur : {0}, {1}"); AF("clk_card_click", "Clic"); AF("clk_button", "Bouton de souris :");
            AF("btn_left", "Gauche"); AF("btn_right", "Droite"); AF("btn_middle", "Milieu"); AF("clk_type", "Type :");
            AF("clk_single", "Clic simple"); AF("clk_double", "Double clic"); AF("clk_interval", "Intervalle entre les clics :");
            AF("clk_rate", "≈ {0} clics par seconde"); AF("clk_card_repeat", "Durée des clics");
            AF("clk_rep_count", "Nombre de clics défini :"); AF("clk_rep_duration", "Cliquer pendant (s) :");
            AF("clk_rep_infinite", "En continu (jusqu’à l’arrêt)"); AF("clk_delay", "Attendre avant de commencer (s) :");
            AF("clk_start", "Démarrer (F6)"); AF("clk_stop", "Arrêter (F6)");
            AF("clk_idle", "Prêt. Appuyez sur F6 pour démarrer ou arrêter à tout moment.");
            AF("clk_running", "En cours : {0} clics"); AF("clk_waiting", "Démarrage dans {0} s…");
            AF("clk_done", "Terminé : {0} clics au total"); AF("clk_bad_interval", "L’intervalle doit être d’au moins 1 ms.");
            AF("st_card_general", "Général"); AF("st_language", "Langue :"); AF("st_theme", "Thème :");
            AF("th_dark", "Sombre"); AF("th_light", "Clair"); AF("st_ontop", "Garder la fenêtre au premier plan");
            AF("st_card_about", "À propos"); AF("st_github", "Ouvrir la page GitHub");

            // Tray / misc
            A("tr_show", "Göster", "Show", "Anzeigen", "Mostrar");
            A("tr_exit", "Çıkış", "Exit", "Beenden", "Salir");
            A("tr_running", "Companian tepside çalışmaya devam ediyor.", "Companian keeps running in the tray.",
                "Companian läuft im Infobereich weiter.", "Companian sigue en la bandeja del sistema.");
            A("err", "Hata", "Error", "Fehler", "Error");
        }
    }
}
