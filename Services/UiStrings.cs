using System.Globalization;

namespace GhostCodeOverlay.Services;

public enum AppLanguage
{
    English = 0,
    Turkish = 1,
    German = 2,
    Spanish = 3,
    French = 4,
    Russian = 5
}

/// <summary>
/// Zero-dependency 6-language global localization (EN, TR, DE, ES, FR, RU).
/// Auto-detects Windows UI culture on first run and supports instant live switching
/// from both the main corner dock and the Settings drawer.
/// </summary>
public static class UiStrings
{
    public static AppLanguage Current { get; set; } = DetectSystemLanguage();

    public static IReadOnlyList<(AppLanguage Lang, string Code, string DisplayName)> AllLanguages { get; } = new[]
    {
        (AppLanguage.English, "EN", "🇬🇧 English"),
        (AppLanguage.Turkish, "TR", "🇹🇷 Türkçe"),
        (AppLanguage.German,  "DE", "🇩🇪 Deutsch"),
        (AppLanguage.Spanish, "ES", "🇪🇸 Español"),
        (AppLanguage.French,  "FR", "🇫🇷 Français"),
        (AppLanguage.Russian, "RU", "🇷🇺 Русский")
    };

    public static AppLanguage DetectSystemLanguage()
    {
        string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return ParseCode(iso) ?? AppLanguage.English;
    }

    public static AppLanguage? ParseCode(string? code) => code?.ToLowerInvariant() switch
    {
        "en" => AppLanguage.English,
        "tr" => AppLanguage.Turkish,
        "de" => AppLanguage.German,
        "es" => AppLanguage.Spanish,
        "fr" => AppLanguage.French,
        "ru" => AppLanguage.Russian,
        _ => null
    };

    public static string CurrentCode => Current switch
    {
        AppLanguage.Turkish => "TR",
        AppLanguage.German => "DE",
        AppLanguage.Spanish => "ES",
        AppLanguage.French => "FR",
        AppLanguage.Russian => "RU",
        _ => "EN"
    };

    public static string CurrentDisplayName => AllLanguages.First(x => x.Lang == Current).DisplayName;

    public static void CycleLanguage()
    {
        int next = ((int)Current + 1) % AllLanguages.Count;
        Current = (AppLanguage)next;
    }

    public static string L(string en, string tr, string de, string es, string fr, string ru) => Current switch
    {
        AppLanguage.Turkish => tr,
        AppLanguage.German => de,
        AppLanguage.Spanish => es,
        AppLanguage.French => fr,
        AppLanguage.Russian => ru,
        _ => en
    };

    // Main Dock Header & Buttons
    public static string ShieldActive => L("SHIELD", "KORUMA", "SCHUTZ", "ESCUDO", "BOUCLIER", "ЗАЩИТА");
    public static string ShieldOff => L("OFF", "YOK", "AUS", "OFF", "OFF", "ВЫКЛ");
    public static string ShieldTooltip => L(
        "WDA_EXCLUDEFROMCAPTURE (0x11) + 1s watchdog active — invisible to OBS, Discord, Zoom, Teams, Meet & browser share",
        "WDA_EXCLUDEFROMCAPTURE (0x11) + 1sn koruma bekçisi aktif — OBS, Discord, Zoom, Teams, Meet ve tarayıcı paylaşımında görünmez",
        "WDA_EXCLUDEFROMCAPTURE (0x11) + 1s Watchdog aktiv — unsichtbar für OBS, Discord, Zoom, Teams & Browser-Freigabe",
        "WDA_EXCLUDEFROMCAPTURE (0x11) + guardián 1s activo — invisible para OBS, Discord, Zoom, Teams y navegador",
        "WDA_EXCLUDEFROMCAPTURE (0x11) + sentinelle 1s active — invisible pour OBS, Discord, Zoom, Teams et navigateur",
        "WDA_EXCLUDEFROMCAPTURE (0x11) + защита 1с активна — невидимо для OBS, Discord, Zoom, Teams и браузера");

    public static string Searching => L("🔎 Scanning", "🔎 Aranıyor", "🔎 Suche...", "🔎 Buscando", "🔎 Recherche", "🔎 Поиск");
    public static string SnapButton => L("🎯 Find Line (F5)", "🎯 Satır Bul (F5)", "🎯 Zeile (F5)", "🎯 Línea (F5)", "🎯 Ligne (F5)", "🎯 Строка (F5)");
    public static string SnapButtonAlt => L("🎯 Find (Alt+F)", "🎯 Bul (Alt+F)", "🎯 Zeile (Alt+F)", "🎯 Línea (Alt+F)", "🎯 Ligne (Alt+F)", "🎯 Строка (Alt+F)");
    public static string MoveButton => L("✋ Move (F4)", "✋ Taşı (F4)", "✋ Bewegen (F4)", "✋ Mover (F4)", "✋ Bouger (F4)", "✋ Двиг. (F4)");
    public static string MoveButtonAlt => L("✋ Move (Alt+G)", "✋ Taşı (Alt+G)", "✋ Bewegen (Alt+G)", "✋ Mover (Alt+G)", "✋ Bouger (Alt+G)", "✋ Двиг. (Alt+G)");
    public static string CodeButton => L("✎ Code", "✎ Kod", "✎ Code", "✎ Código", "✎ Code", "✎ Код");
    public static string VerifyButton => L("🛡 Verify", "🛡 Doğrula", "🛡 Prüfen", "🛡 Verificar", "🛡 Vérifier", "🛡 Тест");
    public static string CloseButton => L("✕ Quit", "✕ Kapat", "✕ Ende", "✕ Salir", "✕ Quitter", "✕ Выход");
    public static string LineWord => L("Line", "Satır", "Zeile", "Línea", "Ligne", "Стр.");
    public static string CursorSourceWord => L("Cursor", "Fare", "Maus", "Cursor", "Curseur", "Курсор");
    public static string LangPillLabel => $"🌐 {CurrentCode}";

    public static string TooltipPlayPause => L("Pause / Resume (F6 / Alt+P)", "Duraklat / Devam (F6 / Alt+P)", "Pause / Fortsetzen (F6 / Alt+P)", "Pausa / Reanudar (F6 / Alt+P)", "Pause / Reprendre (F6 / Alt+P)", "Пауза / Продолжить (F6 / Alt+P)");
    public static string TooltipPrevLine => L("Previous Line (Alt+B)", "Önceki Satır (Alt+B)", "Vorherige Zeile (Alt+B)", "Línea anterior (Alt+B)", "Ligne précédente (Alt+B)", "Предыдущая строка (Alt+B)");
    public static string TooltipNextLine => L("Next Line (Enter / F2 / Alt+N)", "Sonraki Satır (Enter / F2 / Alt+N)", "Nächste Zeile (Enter / F2 / Alt+N)", "Siguiente línea (Enter / F2 / Alt+N)", "Ligne suivante (Entrée / F2 / Alt+N)", "Следующая строка (Enter / F2 / Alt+N)");
    public static string TooltipRestart => L("Restart from Line 1 (Alt+R)", "Baştan Başlat (Alt+R)", "Neu starten (Alt+R)", "Reiniciar desde Línea 1 (Alt+R)", "Redémarrer (Alt+R)", "Сначала (Alt+R)");
    public static string TooltipSpeedDown => L("Slower (F7)", "Yavaşlat (F7)", "Langsamer (F7)", "Más lento (F7)", "Plus lent (F7)", "Медленнее (F7)");
    public static string TooltipSpeedUp => L("Faster (F8)", "Hızlandır (F8)", "Schneller (F8)", "Más rápido (F8)", "Plus rapide (F8)", "Быстрее (F8)");
    public static string TooltipPaste => L("Load from Clipboard (Alt+V)", "Panodan Kod Yükle (Alt+V)", "Aus Zwischenablage laden (Alt+V)", "Cargar del portapapeles (Alt+V)", "Charger du presse-papiers (Alt+V)", "Загрузить из буфера (Alt+V)");
    public static string TooltipSettings => L("Settings & Themes", "Ayarlar & Temalar", "Einstellungen & Designs", "Ajustes y temas", "Paramètres et thèmes", "Настройки и темы");
    public static string FocusPausedBadge => L("🔒 Focus Pause", "🔒 Odak Beklemede", "🔒 Fokus-Pause", "🔒 Pausa foco", "🔒 Pause focus", "🔒 Пауза фокуса");

    // Settings Drawer
    public static string SpeedLabel => L("Typing Speed", "Yazma Hızı", "Schreibtempo", "Velocidad", "Vitesse", "Скорость");
    public static string OpacityLabel => L("Text Opacity", "Kod Opaklığı", "Text-Deckkraft", "Opacidad texto", "Opacité texte", "Прозрачность");
    public static string BackdropLabel => L("Pill Backdrop", "Arka Şerit", "Hintergrund", "Fondo barra", "Arrière-plan", "Фон плашки");
    public static string FontLabel => L("Font Size", "Font Boyutu", "Schriftgröße", "Tamaño fuente", "Taille police", "Размер шрифта");
    public static string LineStepLabel => L("Line Height", "Satır Adımı", "Zeilenhöhe", "Alto de línea", "Hauteur ligne", "Высота строки");
    public static string ThemeLabel => L("Color Theme", "Renk Teması", "Farbschema", "Tema de color", "Thème couleur", "Цветовая тема");
    public static string LanguageLabel => L("Language", "Dil", "Sprache", "Idioma", "Langue", "Язык");
    public static string NextLinePrefix => L("Next →", "Sonraki →", "Nächste →", "Siguiente →", "Suivant →", "Далее →");

    public static string EraseTypedOpt => L("Erase Typed (Zero Overlap)", "Yazılanı Sil (Üst Üste Binmez)", "Getipptes ausblenden", "Borrar escrito (Sin solape)", "Effacer saisi (Sans chev.)", "Скрывать набранное");
    public static string SingleLineOpt => L("Single Line (Inline)", "Tek Satır (Aktif satır üstü)", "Einzelzeile (Inline)", "Una línea (Inline)", "Ligne unique (Inline)", "Одна строка (Inline)");
    public static string AutoCaretOpt => L("Auto-Track Caret", "Oto Satır Ara & Takip Et", "Auto-Cursor-Tracking", "Auto-seguir cursor", "Suivi auto curseur", "Авто-поиск курсора");
    public static string LineWaitOpt => L("Wait at Line End", "Satır Yaz & Bekle", "Am Zeilenende warten", "Esperar fin de línea", "Attendre fin de ligne", "Ждать в конце строки");
    public static string AutoAdvanceOpt => L("Auto-Next (No Enter)", "Enter'sız Oto-Geç", "Auto-Weiter (ohne Enter)", "Auto-avanzar (sin Enter)", "Auto-suivant (sans Entrée)", "Авто-далее (без Enter)");
    public static string TypoOpt => L("Realistic Typos", "Gerçekçi Hata", "Realistische Tippfehler", "Errores realistas", "Fautes réalistes", "Реалистичные опечатки");
    public static string LoopOpt => L("Loop", "Döngü", "Schleife", "Bucle", "Boucle", "Повтор");
    public static string SingleKeyFOpt => L("Single-Key F1–F10", "Tek Tuş F1–F10", "Einzeltasten F1–F10", "Teclas F1–F10", "Touches F1–F10", "Клавиши F1–F10");
    public static string FocusLockOpt => L("Auto-Hide Outside Editor", "Editör Dışında Oto-Gizle", "Außerhalb Editor ausblenden", "Auto-ocultar fuera del editor", "Masquer hors éditeur", "Скрывать вне редактора");
    public static string InstantLineOpt => L("Instant Line (No Wait)", "Anlık Satır (Beklemeden)", "Sofortzeile (ohne Anim.)", "Línea instantánea", "Ligne instantanée", "Мгновенная строка");
    public static string AutoFontBtn => L("⚡ Auto Font", "⚡ Oto Font", "⚡ Auto-Schrift", "⚡ Auto fuente", "⚡ Police auto", "⚡ Авто-шрифт");
    public static string ResetDefaultsBtn => L("↺ Defaults", "↺ Varsayılan", "↺ Standard", "↺ Restablecer", "↺ Par défaut", "↺ Сброс");

    public static string TrayShowHide => L("Show / Hide Overlay (F1 / Alt+H)", "Katmanı Göster / Gizle (F1 / Alt+H)", "Overlay zeigen / ausblenden (F1)", "Mostrar / Ocultar capa (F1)", "Afficher / Masquer (F1)", "Показать / Скрыть (F1)");
    public static string TrayDockToggle => L("Show / Hide Control Dock (F3 / Alt+D)", "Kontrol Şeridini Göster / Gizle (F3)", "Kontrollleiste umschalten (F3)", "Mostrar / Ocultar panel (F3)", "Afficher / Masquer barre (F3)", "Панель управления (F3)");
    public static string TrayVerify => L("🛡 Verify OBS Invisibility", "🛡 OBS Görünmezliğini Doğrula", "🛡 OBS-Unsichtbarkeit prüfen", "🛡 Verificar invisibilidad OBS", "🛡 Vérifier invisibilité OBS", "🛡 Проверить скрытие OBS");
    public static string TrayEdit => L("✎ Edit Code Script", "✎ Kodu Düzenle", "✎ Code bearbeiten", "✎ Editar código", "✎ Modifier le script", "✎ Редактировать код");
    public static string TrayRestart => L("↺ Restart from Line 1 (Alt+R)", "↺ Baştan Başlat (Alt+R)", "↺ Neu starten (Alt+R)", "↺ Reiniciar (Alt+R)", "↺ Redémarrer (Alt+R)", "↺ Сначала (Alt+R)");

    public static string HotkeysSummaryF => L(
        "Hotkeys:  F5 Find  •  F4 Move  •  Alt+Arrows 1px  •  F6 Pause  •  Alt+B Prev  •  Enter/F2 Next  •  F7/F8 Speed  •  F3 Dock  •  F1 Hide  •  F10 QUIT",
        "Kısayollar:  F5 Bul  •  F4 Taşı  •  Alt+Oklar 1px  •  F6 Duraklat  •  Alt+B Önceki  •  Enter/F2 Sonraki  •  F7/F8 Hız  •  F3 Bar  •  F1 Gizle  •  F10 KAPAT",
        "Tasten:  F5 Zeile  •  F4 Bewegen  •  Alt+Pfeile 1px  •  F6 Pause  •  Alt+B Zurück  •  Enter/F2 Weiter  •  F7/F8 Tempo  •  F3 Dock  •  F1 Ausbl.  •  F10 ENDE",
        "Atajos:  F5 Línea  •  F4 Mover  •  Alt+Flechas 1px  •  F6 Pausa  •  Alt+B Ant.  •  Enter/F2 Sig.  •  F7/F8 Vel.  •  F3 Panel  •  F1 Ocultar  •  F10 SALIR",
        "Raccourcis :  F5 Ligne  •  F4 Bouger  •  Alt+Flèches 1px  •  F6 Pause  •  Alt+B Préc.  •  Entrée/F2 Suiv.  •  F7/F8 Vit.  •  F3 Barre  •  F1 Masq.  •  F10 QUITTER",
        "Клавиши:  F5 Строка  •  F4 Двиг.  •  Alt+Стрелки 1px  •  F6 Пауза  •  Alt+B Пред.  •  Enter/F2 Далее  •  F7/F8 Скор.  •  F3 Панель  •  F1 Скрыть  •  F10 ВЫХОД");

    public static string HotkeysSummaryAlt => L(
        "IDE-Safe (F1–F10 free):  Alt+F Find  •  Alt+G Move  •  Alt+Arrows 1px  •  Alt+P Pause  •  Alt+B Prev  •  Enter/Alt+N Next  •  Alt+D Dock  •  Alt+H Hide  •  Alt+Q QUIT",
        "IDE Güvenli (F1–F10 serbest):  Alt+F Bul  •  Alt+G Taşı  •  Alt+Oklar 1px  •  Alt+P Duraklat  •  Alt+B Önceki  •  Enter/Alt+N Sonraki  •  Alt+D Bar  •  Alt+H Gizle  •  Alt+Q KAPAT",
        "IDE-Sicher (F1–F10 frei):  Alt+F Zeile  •  Alt+G Bewegen  •  Alt+Pfeile 1px  •  Alt+P Pause  •  Alt+B Zurück  •  Enter/Alt+N Weiter  •  Alt+D Dock  •  Alt+H Ausbl.  •  Alt+Q ENDE",
        "Modo IDE (F1–F10 libres):  Alt+F Línea  •  Alt+G Mover  •  Alt+Flechas 1px  •  Alt+P Pausa  •  Alt+B Ant.  •  Enter/Alt+N Sig.  •  Alt+D Panel  •  Alt+H Ocultar  •  Alt+Q SALIR",
        "Mode IDE (F1–F10 libres) :  Alt+F Ligne  •  Alt+G Bouger  •  Alt+Flèches 1px  •  Alt+P Pause  •  Alt+B Préc.  •  Entrée/Alt+N Suiv.  •  Alt+D Barre  •  Alt+H Masq.  •  Alt+Q QUITTER",
        "Режим IDE (F1–F10 свободны):  Alt+F Строка  •  Alt+G Двиг.  •  Alt+Стрелки 1px  •  Alt+P Пауза  •  Alt+B Пред.  •  Enter/Alt+N Далее  •  Alt+D Панель  •  Alt+H Скрыть  •  Alt+Q ВЫХОД");

    public static string AlignHint => L(
        "✋ Drag directly onto your code line (Arrows: 1px) • Lock: F4 / Alt+G / Enter",
        "✋ Kod satırının tam üstüne sürükle (Ok tuşları: 1px) • Kilitle: F4 / Alt+G / Enter",
        "✋ Direkt auf die Codezeile ziehen (Pfeile: 1px) • Sperren: F4 / Alt+G / Enter",
        "✋ Arrastra sobre tu línea de código (Flechas: 1px) • Fijar: F4 / Alt+G / Enter",
        "✋ Glissez sur la ligne de code (Flèches : 1px) • Verrouiller : F4 / Alt+G / Entrée",
        "✋ Перетащите на строку кода (Стрелки: 1px) • Закрепить: F4 / Alt+G / Enter");

    // Code Editor Modal
    public static string EditorTitle => L("GHOST CODE EDITOR", "GHOST KOD EDİTÖRÜ", "GHOST CODE-EDITOR", "EDITOR DE CÓDIGO GHOST", "ÉDITEUR DE CODE GHOST", "РЕДАКТОР КОДА GHOST");
    public static string EditorSubtitle => L(
        "  •  Hidden from OBS & screen sharing",
        "  •  Bu pencere de OBS & ekran paylaşımında gizlidir",
        "  •  Unsichtbar für OBS & Bildschirmfreigabe",
        "  •  Oculto en OBS y pantalla compartida",
        "  •  Invisible pour OBS et partage d'écran",
        "  •  Скрыто от OBS и демонстрации экрана");
    public static string EditorPresets => L("Presets:", "Hazır kodlar:", "Vorlagen:", "Plantillas:", "Modèles :", "Шаблоны:");
    public static string EditorOpenFile => L("📂 Open File", "📂 Dosya Aç", "📂 Datei öffnen", "📂 Abrir archivo", "📂 Ouvrir", "📂 Открыть");
    public static string EditorPaste => L("📋 Paste", "📋 Yapıştır", "📋 Einfügen", "📋 Pegar", "📋 Coller", "📋 Вставить");
    public static string EditorClear => L("🗑 Clear", "🗑 Temizle", "🗑 Leeren", "🗑 Limpiar", "🗑 Effacer", "🗑 Очистить");
    public static string EditorHint => L(
        "Tip: Press Ctrl+Enter or Ctrl+S to start prompting immediately",
        "İpucu: Ctrl+Enter veya Ctrl+S ile hemen yazmaya başlayabilirsin",
        "Tipp: Strg+Enter oder Strg+S startet sofort",
        "Consejo: Pulsa Ctrl+Enter o Ctrl+S para empezar al instante",
        "Astuce : Ctrl+Entrée ou Ctrl+S pour démarrer immédiatement",
        "Совет: нажмите Ctrl+Enter или Ctrl+S для быстрого старта");
    public static string EditorCancel => L("Cancel", "İptal", "Abbrechen", "Cancelar", "Annuler", "Отмена");
    public static string EditorApply => L("▶ Start Prompting", "▶ Yazmaya Başla", "▶ Starten", "▶ Iniciar", "▶ Démarrer", "▶ Начать");
    public static string OpenFileDialogTitle => L("Select Code File", "Kod Dosyası Seç", "Codedatei wählen", "Seleccionar archivo", "Choisir un fichier", "Выберите файл кода");
    public static string OpenFileDialogFilter => L(
        "Code Files|*.py;*.js;*.ts;*.tsx;*.cs;*.cpp;*.c;*.h;*.hpp;*.rs;*.go;*.java;*.html;*.css;*.json;*.sql;*.txt|All Files|*.*",
        "Kod Dosyaları|*.py;*.js;*.ts;*.tsx;*.cs;*.cpp;*.c;*.h;*.hpp;*.rs;*.go;*.java;*.html;*.css;*.json;*.sql;*.txt|Tüm Dosyalar|*.*",
        "Codedateien|*.py;*.js;*.ts;*.tsx;*.cs;*.cpp;*.c;*.h;*.hpp;*.rs;*.go;*.java;*.html;*.css;*.json;*.sql;*.txt|Alle Dateien|*.*",
        "Archivos de código|*.py;*.js;*.ts;*.tsx;*.cs;*.cpp;*.c;*.h;*.hpp;*.rs;*.go;*.java;*.html;*.css;*.json;*.sql;*.txt|Todos|*.*",
        "Fichiers code|*.py;*.js;*.ts;*.tsx;*.cs;*.cpp;*.c;*.h;*.hpp;*.rs;*.go;*.java;*.html;*.css;*.json;*.sql;*.txt|Tous|*.*",
        "Файлы кода|*.py;*.js;*.ts;*.tsx;*.cs;*.cpp;*.c;*.h;*.hpp;*.rs;*.go;*.java;*.html;*.css;*.json;*.sql;*.txt|Все файлы|*.*");

    public static string EditorStats(int lines, int chars) => L(
        $"{lines} lines · {chars} chars",
        $"{lines} satır · {chars} karakter",
        $"{lines} Zeilen · {chars} Zeichen",
        $"{lines} líneas · {chars} car.",
        $"{lines} lignes · {chars} car.",
        $"{lines} строк · {chars} симв.");

    // Verification Dashboard
    public static string VerifyWindowTitle => L("GHOST SYSTEM VERIFICATION", "GHOST SİSTEM DOĞRULAMA", "GHOST SYSTEMPRÜFUNG", "VERIFICACIÓN DEL SISTEMA", "VÉRIFICATION SYSTÈME", "ПРОВЕРКА СИСТЕМЫ GHOST");
    public static string VerifyWindowSubtitle => L(
        "  •  Live OBS & Screen-Share Proof Diagnostics",
        "  •  Canlı OBS & Ekran Paylaşımı Kanıt Testi",
        "  •  Live OBS- & Bildschirmfreigabe-Nachweis",
        "  •  Prueba en vivo de OBS y pantalla compartida",
        "  •  Preuve en direct OBS et partage d'écran",
        "  •  Проверка скрытия от OBS и захвата экрана");
    public static string VerifyRerunBtn => L("🔄 Re-Run Checks", "🔄 Yeniden Doğrula", "🔄 Neu prüfen", "🔄 Reverificar", "🔄 Relancer", "🔄 Проверить снова");
    public static string VerifyCloseBtn => L("Close", "Kapat", "Schließen", "Cerrar", "Fermer", "Закрыть");
    public static string VerifyAllPassBanner(int pass, int total) => L(
        $"✅ ALL SYSTEMS VERIFIED ({pass}/{total}) — LIVE-STREAM READY",
        $"✅ TÜM SİSTEMLER DOĞRULANDI ({pass}/{total}) — CANLI YAYINA HAZIR",
        $"✅ ALLE SYSTEME GEPRÜFT ({pass}/{total}) — BEREIT FÜR STREAM",
        $"✅ TODO VERIFICADO ({pass}/{total}) — LISTO PARA DIRECTO",
        $"✅ TOUT EST VÉRIFIÉ ({pass}/{total}) — PRÊT POUR LE LIVE",
        $"✅ ВСЁ ПОДТВЕРЖДЕНО ({pass}/{total}) — ГОТОВО К ЭФИРУ");
    public static string VerifyWarnBanner(int pass, int total) => L(
        $"⚠ {pass}/{total} VERIFIED — CHECK DETAILS BELOW",
        $"⚠ {pass}/{total} DOĞRULANDI — AYRINTILARI KONTROL ET",
        $"⚠ {pass}/{total} GEPRÜFT — DETAILS UNTEN PRÜFEN",
        $"⚠ {pass}/{total} VERIFICADO — REVISA LOS DETALLES",
        $"⚠ {pass}/{total} VÉRIFIÉ — VOIR LES DÉTAILS",
        $"⚠ {pass}/{total} ПРОЙДЕНО — СМ. ПОДРОБНОСТИ НИЖЕ");
    public static string VerifyLeftPreviewLabel => L("Your Monitor (Test Swatch)", "Senin Monitörün (Test Kartı)", "Dein Monitor (Testfeld)", "Tu monitor (Prueba)", "Votre écran (Test)", "Ваш монитор (Тест)");
    public static string VerifyRightPreviewLabel => L("What OBS / Screen Share Sees", "OBS / Ekran Paylaşımının Gördüğü", "Was OBS / Freigabe sieht", "Lo que ve OBS / Pantalla", "Ce que voit OBS / Partage", "Что видит OBS / Захват");
    public static string VerifySwatchCaption => L("Magenta Sentinel", "Parlak Pembe Test", "Magenta-Marker", "Marcador Magenta", "Marqueur Magenta", "Розовый маркер");
    public static string VerifyProofCaptionPass => L("Sentinel NOT captured — 100% invisible!", "Pembe kart YAKALANMADI — %100 görünmez!", "Marker NICHT erfasst — 100% unsichtbar!", "NO capturado — ¡100% invisible!", "NON capturé — 100 % invisible !", "НЕ захвачено — 100% невидимо!");
    public static string VerifyProofCaptionFail => L("Warning: Sentinel appeared in capture!", "Uyarı: Test kartı yakalamada göründü!", "Warnung: Marker in Aufnahme sichtbar!", "Aviso: ¡El marcador apareció!", "Attention : marqueur capturé !", "Внимание: маркер попал в захват!");
    public static string VerifyLastVerified => L("Last verified", "Son doğrulama", "Zuletzt geprüft", "Última verificación", "Dernière vérif.", "Проверено");

    public static string VerifyRowOs => L("Windows DWM Capture Exclusion Support", "Windows DWM Yakalama Desteği", "Windows DWM Aufnahmeschutz", "Soporte Windows DWM", "Support Windows DWM", "Поддержка Windows DWM");
    public static string VerifyRowMainShield => L("Main Inline Ghost Overlay Shield", "Ana Hayalet Kod Katmanı Kalkanı", "Haupt-Overlay-Schutz", "Escudo de capa principal", "Bouclier calque principal", "Защита основного оверлея");
    public static string VerifyRowDockShield => L("Corner Control Dock Shield", "Kontrol Şeridi Kalkanı", "Kontrollleiste-Schutz", "Escudo del panel de control", "Bouclier panneau contrôle", "Защита панели управления");
    public static string VerifyRowDockDetailOk => L("0x11 active + WS_EX_NOACTIVATE (never steals editor focus)", "0x11 aktif + WS_EX_NOACTIVATE (editör odağını çalmaz)", "0x11 aktiv + WS_EX_NOACTIVATE (kein Fokusverlust)", "0x11 activo + WS_EX_NOACTIVATE (sin robar foco)", "0x11 actif + WS_EX_NOACTIVATE (ne vole pas le focus)", "0x11 активен + WS_EX_NOACTIVATE (не перехватывает фокус)");
    public static string VerifyRowDockDetailFail => L("Control dock shield not verified", "Kontrol şeridi koruması doğrulanamadı", "Schutz der Kontrollleiste nicht bestätigt", "Escudo del panel no verificado", "Bouclier du panneau non vérifié", "Защита панели не подтверждена");
    public static string VerifyRowModalShield => L("Diagnostics & Code Editor Shield", "Doğrulama & Kod Editörü Kalkanı", "Diagnose- & Editor-Schutz", "Escudo de diagnóstico y editor", "Bouclier diagnostic et éditeur", "Защита диагностики и редактора");
    public static string VerifyRowStealth => L("Alt+Tab & Taskbar Thumbnail Stealth", "Alt+Tab & Görev Çubuğu Gizliliği", "Alt+Tab & Taskleisten-Tarnung", "Oculto en Alt+Tab y barra", "Masqué dans Alt+Tab / barre", "Скрытие из Alt+Tab и панели задач");
    public static string VerifyRowStealthOk => L("WS_EX_TOOLWINDOW active, WS_EX_APPWINDOW cleared", "WS_EX_TOOLWINDOW aktif, WS_EX_APPWINDOW kapalı", "WS_EX_TOOLWINDOW aktiv, WS_EX_APPWINDOW aus", "WS_EX_TOOLWINDOW activo, WS_EX_APPWINDOW desactivado", "WS_EX_TOOLWINDOW actif, WS_EX_APPWINDOW désactivé", "WS_EX_TOOLWINDOW активен, WS_EX_APPWINDOW снят");
    public static string VerifyRowStealthFail => L("WS_EX_TOOLWINDOW missing", "WS_EX_TOOLWINDOW eksik", "WS_EX_TOOLWINDOW fehlt", "Falta WS_EX_TOOLWINDOW", "WS_EX_TOOLWINDOW manquant", "WS_EX_TOOLWINDOW не установлен");
    public static string VerifyRowBitBlt => L("Live Screen-Capture Pixel Proof (BitBlt)", "Canlı Ekran Yakalama Piksel Kanıtı (BitBlt)", "Live-Pixel-Aufnahmenachweis (BitBlt)", "Prueba de píxeles en vivo (BitBlt)", "Preuve pixels en direct (BitBlt)", "Проверка захвата пикселей (BitBlt)");
    public static string VerifyRowBitBltOk => L("Sentinel excluded — invisible to OBS / Discord / Zoom", "Pembe kart yakalanmadı — OBS / Discord / Zoom göremez", "Marker ausgeschlossen — unsichtbar für OBS / Discord / Zoom", "Excluido — invisible para OBS / Discord / Zoom", "Exclu — invisible pour OBS / Discord / Zoom", "Исключено — невидимо для OBS / Discord / Zoom");
    public static string VerifyRowBitBltFail => L("Sentinel color detected in capture!", "Test kartı yakalamada tespit edildi!", "Markerfarbe in Aufnahme erkannt!", "¡Color detectado en la captura!", "Couleur détectée dans la capture !", "Маркер обнаружен при захвате!");
    public static string VerifyRowCaret => L("Active Code-Line & Caret Tracker", "Aktif Kod Satırı & İmleç Takibi", "Aktive Codezeile & Cursor-Tracking", "Rastreador de línea y cursor", "Suivi ligne et curseur", "Отслеживание строки и курсора");
    public static string VerifyRowCaretWait => L("No active editor caret yet — click a code line and press F5", "Henüz editörde aktif satır seçili değil — editöre tıklayıp F5 bas", "Noch kein aktiver Cursor — Codezeile anklicken & F5 drücken", "Sin cursor activo — haz clic en el editor y pulsa F5", "Aucun curseur actif — cliquez une ligne et appuyez sur F5", "Курсор не найден — кликните по строке в редакторе и нажмите F5");
    public static string VerifyRowInput => L("Keyboard Observer (AltGr) & Global Hotkeys", "Klavye Dinleyici (AltGr) & Global Kısayollar", "Tastatur-Beobachter (AltGr) & Hotkeys", "Monitor de teclado (AltGr) y atajos", "Observateur clavier (AltGr) et raccourcis", "Наблюдатель клавиатуры (AltGr) и хоткеи");
    public static string VerifyRowInputDetail(bool hookOk, int count, int failedCount = 0)
    {
        string conflictNote = failedCount > 0 ? $" ({failedCount} busy in another app)" : string.Empty;
        string conflictNoteTr = failedCount > 0 ? $" ({failedCount} kısayol başka uygulamada)" : string.Empty;
        return L(
            $"WH_KEYBOARD_LL: {(hookOk ? "Active" : "Inactive")} • AltGr ready • {count} global hotkeys registered{conflictNote}",
            $"WH_KEYBOARD_LL: {(hookOk ? "Aktif" : "Kapalı")} • AltGr hazır • {count} global kısayol kayıtlı{conflictNoteTr}",
            $"WH_KEYBOARD_LL: {(hookOk ? "Aktiv" : "Inaktiv")} • AltGr bereit • {count} globale Hotkeys{conflictNote}",
            $"WH_KEYBOARD_LL: {(hookOk ? "Activo" : "Inactivo")} • AltGr listo • {count} atajos globales{conflictNote}",
            $"WH_KEYBOARD_LL : {(hookOk ? "Actif" : "Inactif")} • AltGr prêt • {count} raccourcis globaux{conflictNote}",
            $"WH_KEYBOARD_LL: {(hookOk ? "Активен" : "Выкл")} • AltGr готов • {count} глобальных клавиш{conflictNote}");
    }

    public static string ToastPrevLine => L("⏮ Back 1 line", "⏮ 1 satır geri dönüldü", "⏮ 1 Zeile zurück", "⏮ 1 línea atrás", "⏮ Reculé d'une ligne", "⏮ Назад на 1 строку");
    public static string ToastAutoFontRestored => L("⚡ Auto font & line-height matching enabled", "⚡ Otomatik font & satır boyu eşleme açıldı", "⚡ Auto-Schrift & Zeilenhöhe aktiv", "⚡ Auto-ajuste de fuente activado", "⚡ Police & hauteur auto activées", "⚡ Авто-размер шрифта включён");
    public static string ToastDefaultsRestored => L("↺ Default settings restored", "↺ Varsayılan ayarlar geri yüklendi", "↺ Standardwerte wiederhergestellt", "↺ Ajustes predeterminados restaurados", "↺ Paramètres par défaut restaurés", "↺ Настройки сброшены");

    // Toasts & Warnings
    public static string ToastCompleted => L("✓ Script completed! (Restart: Alt+R • Clipboard: Alt+V)", "✓ Kod tamamlandı! (Baştan: Alt+R • Pano: Alt+V)", "✓ Fertig! (Neu: Alt+R • Zwischenablage: Alt+V)", "✓ ¡Código completado! (Alt+R / Alt+V)", "✓ Script terminé ! (Alt+R / Alt+V)", "✓ Код завершён! (Alt+R / Alt+V)");
    public static string ToastSearchingStartup => L("🔎 Scanning for active code line... • Quit: F10 / Alt+Q", "🔎 Kod satırı aranıyor... • Kapat: F10 / Alt+Q", "🔎 Suche aktive Codezeile... • Ende: F10 / Alt+Q", "🔎 Buscando línea de código... • Salir: F10", "🔎 Recherche de la ligne... • Quitter : F10", "🔎 Поиск активной строки... • Выход: F10");
    public static string ToastLineFound(string method) => L($"🎯 Locked onto code line ({method})!", $"🎯 Kod satırı bulundu ({method})!", $"🎯 Codezeile erkannt ({method})!", $"🎯 Línea detectada ({method})!", $"🎯 Ligne verrouillée ({method}) !", $"🎯 Строка найдена ({method})!");
    public static string ToastMouseSnapped => L("🎯 Snapped to cursor (Nudge: Alt+Arrows)", "🎯 Fare konumuna oturtuldu (Alt+Oklar)", "🎯 An Mausposition fixiert (Alt+Pfeile)", "🎯 Fijado al cursor (Alt+Flechas)", "🎯 Fixé au curseur (Alt+Flèches)", "🎯 Привязано к курсору (Alt+Стрелки)");
    public static string ToastClickEditorHint => L("🔎 Click any code line in your editor and press F5 / Alt+F", "🔎 Editörde bir satıra tıkla ve F5 / Alt+F bas", "🔎 Codezeile anklicken & F5 / Alt+F drücken", "🔎 Haz clic en una línea y pulsa F5 / Alt+F", "🔎 Cliquez une ligne puis F5 / Alt+F", "🔎 Кликните по строке и нажмите F5 / Alt+F");
    public static string ToastMoveOn => L("✋ Drag onto your code line, press F4 / Enter to lock", "✋ Satırı sürükle, bitince F4 / Enter", "✋ Auf Zeile ziehen, F4 / Enter zum Sperren", "✋ Arrastra a la línea, F4 / Enter para fijar", "✋ Glissez sur la ligne, F4 / Entrée", "✋ Перетащите на строку, F4 / Enter");
    public static string ToastMoveLocked => L("🔒 Locked to code line — type right through!", "🔒 Satıra kilitlendi — doğrudan üstüne yaz!", "🔒 Fixiert — einfach lostippen!", "🔒 ¡Fijado — escribe directamente!", "🔒 Verrouillé — tapez directement !", "🔒 Закреплено — можно печатать!");
    public static string ToastResumed => L("Resumed ▶", "Devam ediyor ▶", "Fortgesetzt ▶", "Reanudado ▶", "Repris ▶", "Продолжено ▶");
    public static string ToastPaused => L("Paused ⏸", "Duraklatıldı ⏸", "Pausiert ⏸", "Pausado ⏸", "En pause ⏸", "Пауза ⏸");
    public static string ToastRestarted => L("Restarted from Line 1 ↺", "Baştan yazılıyor ↺", "Ab Zeile 1 neu gestartet ↺", "Reiniciado desde Línea 1 ↺", "Redémarré Ligne 1 ↺", "Сначала со строки 1 ↺");
    public static string ToastVisibleShielded => L("Visible (🔒 OBS/Share hidden)", "Görünür (🔒 OBS/Yayın gizli)", "Sichtbar (🔒 OBS-geschützt)", "Visible (🔒 Oculto en OBS)", "Visible (🔒 Masqué OBS)", "Видимо (🔒 Скрыто в OBS)");
    public static string ToastSpeed(double s) => L($"Speed: {s:0.00}x", $"Hız: {s:0.00}x", $"Tempo: {s:0.00}x", $"Velocidad: {s:0.00}x", $"Vitesse : {s:0.00}x", $"Скорость: {s:0.00}x");
    public static string ToastClipboardEmpty => L("Clipboard has no text", "Panoda metin yok", "Zwischenablage leer", "Portapapeles vacío", "Presse-papiers vide", "Буфер обмена пуст");
    public static string ToastClipboardLoaded => L("Loaded code from clipboard 📋", "Panodaki kod yazılıyor 📋", "Aus Zwischenablage geladen 📋", "Código cargado del portapapeles 📋", "Chargé du presse-papiers 📋", "Загружено из буфера 📋");
    public static string ToastClipboardFailed => L("Could not read clipboard", "Panoya erişilemedi", "Zwischenablage gesperrt", "Error de portapapeles", "Erreur presse-papiers", "Ошибка буфера обмена");
    public static string ToastFileLoaded(string name) => L($"Loaded {name}", $"{name} yüklendi", $"{name} geladen", $"{name} cargado", $"{name} chargé", $"Загружено: {name}");
    public static string ToastFileTooLarge => L("File too large (max 512 KB)", "Dosya çok büyük (maks. 512 KB)", "Datei zu groß (max. 512 KB)", "Archivo muy grande (máx. 512 KB)", "Fichier trop grand (max 512 Ko)", "Файл слишком большой (макс. 512 КБ)");
    public static string ToastFileBinary => L("Binary files are not supported", "İkili (binary) dosya desteklenmiyor", "Binärdateien nicht unterstützt", "Archivos binarios no soportados", "Fichiers binaires non pris en charge", "Бинарные файлы не поддерживаются");
    public static string ToastFileFailed => L("Could not read file", "Dosya okunamadı", "Datei nicht lesbar", "No se pudo leer", "Lecture impossible", "Не удалось прочитать файл");
    public static string ToastNewCode => L("Prompting new script ✎", "Yeni kod yazılıyor ✎", "Neuer Code gestartet ✎", "Nuevo código cargado ✎", "Nouveau script lancé ✎", "Новый код загружен ✎");
    public static string ShieldFailMessage => L(
        "Windows capture exclusion (WDA_EXCLUDEFROMCAPTURE) could not be enabled; hiding overlay fail-closed.",
        "Windows yakalama koruması (WDA_EXCLUDEFROMCAPTURE) etkinleştirilemediği için pencere güvenlik amacıyla gizlendi.",
        "Windows-Aufnahmeschutz (WDA_EXCLUDEFROMCAPTURE) fehlgeschlagen; Overlay wurde sicherheitshalber ausgeblendet.",
        "No se pudo activar WDA_EXCLUDEFROMCAPTURE; la capa se ocultó por seguridad.",
        "Impossible d'activer WDA_EXCLUDEFROMCAPTURE ; calque masqué par sécurité.",
        "Не удалось включить WDA_EXCLUDEFROMCAPTURE; окно скрыто для безопасности.");
    public static string ShieldFailTitle => L("Capture Shield", "Garanti Koruma", "Aufnahmeschutz", "Escudo de captura", "Bouclier capture", "Защита захвата");
}
