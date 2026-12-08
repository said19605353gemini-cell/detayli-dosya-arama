# 🔍 WizFile Ultra — Hızlı ve Basit Dosya Arama Aracı (.NET 4.8 / WPF)

Son kullanıcılar için sade, hızlı ve kullanımı kolay Windows dosya arama uygulaması. Diskinizdeki dosyaları doğrudan NTFS dosya tablosu (**$MFT**) veya çoklu iş parçacıklı hızlı Win32 tarama ile saniyeler içinde bulur.

---

## 🌟 Özellikler

- **🔍 Dosya ve Klasör Arama:** Karmaşık geliştirici araçları ve gereksiz menüler olmadan dosya veya klasör adıyla anında arama yapın (`turbodm` yazdığınızda eşleşen klasörleri, dosyaları ve o klasörlerin içindeki tüm alt dosya/klasörleri tek listede gösterir).
- **💾 En Son Tarama ve Ayarlar Korunur:** Program açıldığında siz **`🔄 Yeniden Tara`** butonuna basmadığınız sürece diski baştan taramaz; en son taradığınız dosya listesi, arama metni ve seçimleriniz anında hazır yüklenir.
- **🚫 Uzantı Kısıtlaması Yok:** Varsayılan olarak `.exe`, `.pdf`, `.docx`, `.zip`, `.jpg`, `.mp4` dahil bilgisayarınızdaki tüm dosya türleri kısıtlama olmadan aranır. İsterseniz isteğe bağlı uzantı kutusuyla belirli uzantılara odaklanabilirsiniz.
- **📍 Konum & Klasör Seçimi:** Tüm bilgisayarda, seçtiğiniz sürücüde (`C:\`, `D:\`) veya belirlediğiniz tek bir klasörde arama yapabilirsiniz.
- **🪟 Doğrudan Windows Sağ Tık Menüsü:** Bir dosyaya sağ tıkladığınızda en üstte **`📂 İçeren Klasörü Aç`** ve kopyalama seçenekleriyle birlikte doğrudan yerel Windows bağlam menüsü (*Aç, Birlikte Aç, Notepad++, Özellikler vb.*) açılır.
- **⏹ İstediğiniz An Durdurun:** Devam eden taramayı tek tıkla durdurup o ana kadar bulunan dosyalarda arama yapmaya devam edebilirsiniz.
- **🌐 9 Dil Desteği:** Türkçe, English, Deutsch, Français, Español, Русский, 中文, 日本語, العربية.

---

## 📥 İndirme ve Kullanım
- Kurulum gerektirmez, en son sürümü indirip çift tıklayarak çalıştırabilirsiniz:
  👉 **[WizFile Ultra İndir (.exe & .zip)](https://github.com/said19605353gemini-cell/detayli-dosya-arama/releases/latest)**

---

## 🛠️ Yerel Derleme
```bash
git clone https://github.com/said19605353gemini-cell/detayli-dosya-arama.git
cd detayli-dosya-arama
dotnet build -c Release
```
Çalıştırılabilir dosya: `bin\Release\net48\WizFileUltra.exe`

---

## 📄 Lisans
MIT License
