// PhoneBox interface translations for the settings page's "Follow the computer lock, sleep and resume" option on Windows. See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.kiosk.followWindowsLock": "Show the night screen when Windows locks. Sleep the selected phone when the PC sleeps and return to the PhoneBox home page after wake and unlock. ADB is required. Enter a PIN, pattern or password manually.",
      "s.kiosk.chooseWindowsPhone": "Select a phone under “Phone to use” to enable sleep and wake."
    }
  },
  "tr": {
    "strings": {
      "s.kiosk.followWindowsLock": "Windows kilitlendiğinde gece ekranını göster. Bilgisayar uyuduğunda seçili telefonu uyut, uyandığında ve kilit açıldığında PhoneBox ana sayfasını aç. ADB gerekir. PIN, desen veya parola elle girilir.",
      "s.kiosk.chooseWindowsPhone": "Uyku ve uyandırma için kullanılacak telefonu seçin."
    }
  },
  "de": {
    "strings": {
      "s.kiosk.followWindowsLock": "Beim Sperren von Windows den Nachtbildschirm zeigen. Wenn der PC schläft, das gewählte Telefon in den Ruhezustand versetzen. Nach dem Aufwachen und Entsperren die PhoneBox-Startseite öffnen. ADB erforderlich. PIN, Muster oder Passwort selbst eingeben.",
      "s.kiosk.chooseWindowsPhone": "Für Ruhezustand und Aufwecken ein Telefon auswählen."
    }
  },
  "fr": {
    "strings": {
      "s.kiosk.followWindowsLock": "Afficher l’écran de nuit au verrouillage de Windows. Mettre le téléphone choisi en veille avec le PC et ouvrir l’accueil de PhoneBox au réveil après déverrouillage. ADB requis. Saisir le code, le schéma ou le mot de passe manuellement.",
      "s.kiosk.chooseWindowsPhone": "Choisissez un téléphone pour la mise en veille et le réveil."
    }
  },
  "es": {
    "strings": {
      "s.kiosk.followWindowsLock": "Mostrar la pantalla nocturna al bloquear Windows. Suspender el teléfono seleccionado cuando el PC entre en suspensión y abrir el inicio de PhoneBox al reactivarlo y desbloquearlo. Requiere ADB. Introduce el PIN, patrón o contraseña manualmente.",
      "s.kiosk.chooseWindowsPhone": "Selecciona un teléfono para activar la suspensión y la reactivación."
    }
  },
  "it": {
    "strings": {
      "s.kiosk.followWindowsLock": "Mostra la schermata notturna al blocco di Windows. Sospendi il telefono scelto quando il PC va in sospensione e apri la home di PhoneBox al risveglio dopo lo sblocco. Richiede ADB. Inserisci PIN, sequenza o password manualmente.",
      "s.kiosk.chooseWindowsPhone": "Scegli un telefono per la sospensione e la riattivazione."
    }
  },
  "pt": {
    "strings": {
      "s.kiosk.followWindowsLock": "Mostrar o ecrã noturno ao bloquear o Windows. Suspender o telemóvel escolhido com o PC e abrir a página inicial do PhoneBox ao retomar após o desbloqueio. Requer ADB. Introduza o PIN, padrão ou palavra-passe manualmente.",
      "s.kiosk.chooseWindowsPhone": "Escolha um telemóvel para suspender e reativar."
    }
  },
  "pt-BR": {
    "strings": {
      "s.kiosk.followWindowsLock": "Mostrar a tela noturna ao bloquear o Windows. Suspender o celular selecionado junto com o PC e abrir a página inicial do PhoneBox ao retomar após o desbloqueio. Requer ADB. Digite o PIN, padrão ou senha manualmente.",
      "s.kiosk.chooseWindowsPhone": "Escolha um celular para suspender e reativar."
    }
  },
  "ro": {
    "strings": {
      "s.kiosk.followWindowsLock": "Afișează ecranul de noapte la blocarea Windows. Pune telefonul ales în repaus odată cu PC-ul și deschide pagina principală PhoneBox după trezire și deblocare. Necesită ADB. Introdu manual codul PIN, modelul sau parola.",
      "s.kiosk.chooseWindowsPhone": "Alege un telefon pentru repaus și trezire."
    }
  },
  "nl": {
    "strings": {
      "s.kiosk.followWindowsLock": "Toon het nachtscherm als Windows vergrendelt. Zet de gekozen telefoon samen met de pc in de slaapstand en open de startpagina van PhoneBox na ontwaken en ontgrendelen. ADB vereist. Voer pincode, patroon of wachtwoord zelf in.",
      "s.kiosk.chooseWindowsPhone": "Kies een telefoon voor de slaapstand en het ontwaken."
    }
  },
  "pl": {
    "strings": {
      "s.kiosk.followWindowsLock": "Po zablokowaniu Windows pokaż ekran nocny. Uśpij wybrany telefon razem z komputerem, a po wybudzeniu i odblokowaniu otwórz stronę główną PhoneBox. Wymaga ADB. Wprowadź PIN, wzór lub hasło ręcznie.",
      "s.kiosk.chooseWindowsPhone": "Wybierz telefon do usypiania i wybudzania."
    }
  },
  "ru": {
    "strings": {
      "s.kiosk.followWindowsLock": "Показывать ночной экран при блокировке Windows. При переходе ПК в сон гасить экран выбранного телефона, после пробуждения и разблокировки открывать главную страницу PhoneBox. Нужен ADB. PIN-код, графический ключ или пароль вводятся вручную.",
      "s.kiosk.chooseWindowsPhone": "Для сна и пробуждения выберите устройство в разделе «Какой телефон использовать»."
    }
  },
  "el": {
    "strings": {
      "s.kiosk.followWindowsLock": "Εμφάνιση νυχτερινής οθόνης στο κλείδωμα των Windows. Αναστολή του επιλεγμένου τηλεφώνου μαζί με τον υπολογιστή και άνοιγμα της αρχικής σελίδας του PhoneBox μετά την αφύπνιση και το ξεκλείδωμα. Απαιτείται ADB. Εισαγάγετε PIN, μοτίβο ή κωδικό μη αυτόματα.",
      "s.kiosk.chooseWindowsPhone": "Επιλέξτε τηλέφωνο για αναστολή και αφύπνιση."
    }
  },
  "vi": {
    "strings": {
      "s.kiosk.followWindowsLock": "Hiện màn hình ban đêm khi khóa Windows. Cho điện thoại đã chọn ngủ cùng máy tính và mở trang chủ PhoneBox sau khi đánh thức và mở khóa. Cần ADB. Nhập mã PIN, hình mở khóa hoặc mật khẩu thủ công.",
      "s.kiosk.chooseWindowsPhone": "Chọn điện thoại để bật chế độ ngủ và đánh thức."
    }
  },
  "zh": {
    "strings": {
      "s.kiosk.followWindowsLock": "Windows 锁定时显示夜间屏幕。电脑睡眠时让所选手机休眠，唤醒并解锁后打开 PhoneBox 主页。需要 ADB。请手动输入 PIN 码、图案或密码。",
      "s.kiosk.chooseWindowsPhone": "请选择要休眠和唤醒的手机。"
    }
  },
  "ja": {
    "strings": {
      "s.kiosk.followWindowsLock": "Windows のロック時に夜間画面を表示します。PC と一緒に選択したスマートフォンをスリープさせ、復帰してロックを解除したら PhoneBox のホームを開きます。ADB が必要です。PIN、パターン、パスワードは手動で入力してください。",
      "s.kiosk.chooseWindowsPhone": "スリープと復帰の対象となるスマートフォンを選択してください。"
    }
  },
  "ko": {
    "strings": {
      "s.kiosk.followWindowsLock": "Windows가 잠기면 야간 화면을 표시합니다. PC가 절전 모드에 들어가면 선택한 휴대폰 화면을 끄고, 절전 모드와 잠금이 해제되면 PhoneBox 홈을 엽니다. ADB가 필요합니다. PIN, 패턴 또는 비밀번호는 직접 입력하세요.",
      "s.kiosk.chooseWindowsPhone": "절전 모드와 깨우기에 사용할 휴대폰을 선택하세요."
    }
  },
  "id": {
    "strings": {
      "s.kiosk.followWindowsLock": "Tampilkan layar malam saat Windows terkunci. Tidurkan ponsel yang dipilih saat PC tidur dan buka beranda PhoneBox setelah PC bangun dan kunci dibuka. Memerlukan ADB. Masukkan PIN, pola, atau kata sandi secara manual.",
      "s.kiosk.chooseWindowsPhone": "Pilih ponsel untuk mode tidur dan bangun."
    }
  },
  "th": {
    "strings": {
      "s.kiosk.followWindowsLock": "แสดงหน้าจอกลางคืนเมื่อล็อก Windows ให้โทรศัพท์ที่เลือกพักพร้อมกับพีซี แล้วเปิดหน้าแรกของ PhoneBox หลังจากปลุกและปลดล็อก ต้องใช้ ADB โปรดป้อน PIN รูปแบบ หรือรหัสผ่านด้วยตนเอง",
      "s.kiosk.chooseWindowsPhone": "เลือกโทรศัพท์ที่จะพักและปลุก"
    }
  },
  "uk": {
    "strings": {
      "s.kiosk.followWindowsLock": "Показувати нічний екран під час блокування Windows. Коли ПК засинає, вимикати екран вибраного телефона, а після пробудження й розблокування відкривати головну сторінку PhoneBox. Потрібен ADB. PIN-код, графічний ключ або пароль вводяться вручну.",
      "s.kiosk.chooseWindowsPhone": "Виберіть телефон для переходу в режим сну й пробудження."
    }
  },
  "hi": {
    "strings": {
      "s.kiosk.followWindowsLock": "Windows लॉक होने पर रात की स्क्रीन दिखाएँ। पीसी के सोने पर चुने हुए फ़ोन को सुलाएँ और जागने व अनलॉक होने पर PhoneBox का होम पेज खोलें। ADB ज़रूरी है। पिन, पैटर्न या पासवर्ड खुद डालें।",
      "s.kiosk.chooseWindowsPhone": "सुलाने और जगाने के लिए फ़ोन चुनें।"
    }
  },
  "cs": {
    "strings": {
      "s.kiosk.followWindowsLock": "Při zamknutí Windows zobrazit noční obrazovku. Uspat vybraný telefon společně s počítačem a po probuzení a odemknutí otevřít domovskou stránku PhoneBox. Vyžaduje ADB. PIN, gesto nebo heslo zadejte ručně.",
      "s.kiosk.chooseWindowsPhone": "Vyberte telefon pro uspání a probuzení."
    }
  },
  "ar": {
    "strings": {
      "s.kiosk.followWindowsLock": "عرض الشاشة الليلية عند قفل Windows. يدخل الهاتف المحدد في وضع السكون مع الكمبيوتر وتفتح صفحة PhoneBox الرئيسية بعد الاستيقاظ وإلغاء القفل. يلزم ADB. أدخل رمز PIN أو النمط أو كلمة المرور يدويًا.",
      "s.kiosk.chooseWindowsPhone": "اختر هاتفًا للسكون والاستيقاظ."
    }
  },
  "zh-Hant": {
    "strings": {
      "s.kiosk.followWindowsLock": "Windows 鎖定時顯示夜間畫面。電腦睡眠時讓所選手機休眠，喚醒並解鎖後開啟 PhoneBox 首頁。需要 ADB。請手動輸入 PIN 碼、圖形或密碼。",
      "s.kiosk.chooseWindowsPhone": "請選擇要休眠和喚醒的手機。"
    }
  },
  "fa": {
    "strings": {
      "s.kiosk.followWindowsLock": "هنگام قفل شدن Windows صفحهٔ شب را نشان بده. گوشی انتخابی را همراه رایانه به خواب ببر و پس از بیداری و باز شدن قفل، صفحهٔ اصلی PhoneBox را باز کن. به ADB نیاز است. پین، الگو یا گذرواژه را دستی وارد کنید.",
      "s.kiosk.chooseWindowsPhone": "برای خواب و بیداری یک گوشی انتخاب کنید."
    }
  }
}));
