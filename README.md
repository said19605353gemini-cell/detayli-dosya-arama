# 🔍 WizFile Ultra — Hızlı ve Basit Dosya Arama Aracı (.NET 4.8 / WPF)

Son kullanıcılar için sade, hızlı ve kullanımı kolay Windows dosya arama uygulaması. Diskinizdeki dosyaları doğrudan NTFS dosya tablosu (**$MFT**) veya çoklu iş parçacıklı hızlı Win32 tarama ile saniyeler içinde bulur.

---

## 🌟 Özellikler

- **🔍 Dosya ve Klasör Arama:** Karmaşık geliştirici araçları ve gereksiz menüler olmadan dosya veya klasör adıyla anında arama yapın (`turbodm` yazdığınızda eşleşen klasörleri, dosyaları ve o klasörlerin içindeki tüm alt dosya/klasörleri tek listede gösterir).
- **💾 Sürücü Bazlı Kalıcı Önbellek & Eski Aramalar:** `C:\`, `D:\` veya seçili klasörleri ayrı ayrı taradığınızda diğer taranan sürücülerin kayıtları silinmez; tümü diske kalıcı kaydedilir ve programı kapatıp açsanız bile yeniden tarama yapmadan anında aranır. Ayrıca `🕒` butonuyla eski aramalarınıza tek tıkla dönebilirsiniz.
- **🚫 Uzantı Kısıtlaması Yok:** Varsayılan olarak `.exe`, `.pdf`, `.docx`, `.zip`, `.jpg`, `.mp4` dahil bilgisayarınızdaki tüm dosya türleri kısıtlama olmadan aranır. İsterseniz isteğe bağlı uzantı kutusuyla belirli uzantılara odaklanabilirsiniz.
- **📍 Konum & Klasör Seçimi:** Tüm bilgisayarda, seçtiğiniz sürücüde (`C:\`, `D:\`) veya belirlediğiniz tek bir klasörde arama yapabilirsiniz.
- **🪟 Doğrudan Windows Sağ Tık Menüsü:** Bir dosyaya sağ tıkladığınızda en üstte **`📂 İçeren Klasörü Aç`** ve kopyalama seçenekleriyle birlikte doğrudan yerel Windows bağlam menüsü (*Aç, Birlikte Aç, Notepad++, Özellikler vb.*) açılır.
- **⏹ İstediğiniz An Durdurun:** Devam eden taramayı tek tıkla durdurup o ana kadar bulunan dosyalarda arama yapmaya devam edebilirsiniz.
- **🌐 9 Dil Desteği:** Türkçe, English, Deutsch, Français, Español, Русский, 中文, 日本語, العربية.

---

## 📥 İndirme ve Kullanım
- Kurulum gerektirmez, en son sürümü indirip çift tıklayarak çalıştırabilirsiniz:
  👉 **[WizFile Ultra İndir (.exe & .zip)](https://github.com/said19605353gemini-cell/detayli-dosya-arama/releases/latest)**
- Kod imzalama altyapısı [SignPath Foundation](https://signpath.org) açık kaynak programı ve [SignPath.io](https://signpath.io) (`signpath/github-action-submit-signing-request`) ile entegredir *(onay sonrası tüm sürümler doğrudan SignPath Foundation sertifikasıyla imzalanır; "Free code signing provided by SignPath.io, certificate by SignPath Foundation")*.

---

## 🔐 İmza ve Doğrulama (Ücretsiz GitHub Güvenlik Katmanı)
- **GitHub Build Provenance (Sigstore Keyless İmza):** Tüm yayın dosyaları `.github/workflows/build.yml` içinde `actions/attest-build-provenance` ile kriptografik olarak imzalanır. Dosyanın doğrudan bu depodan üretildiğini doğrulamak için:
  ```bash
  gh attestation verify WizFileUltra.exe --owner said19605353gemini-cell
  ```
- **Windows Authenticode & SignPath Foundation Desteği:**
  - `.github/workflows/build.yml` iş akışı [SignPath Foundation](https://signpath.org) açık kaynak kod imzalama hattıyla (`signpath/github-action-submit-signing-request@v3`) doğrudan uyumludur.
  - Repo **Settings → Secrets and variables → Actions** altında `SIGNPATH_API_TOKEN` ve `SIGNPATH_ORGANIZATION_ID` tanımlandığında (isteğe bağlı `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG`, `SIGNPATH_ARTIFACT_CONFIG_SLUG`), derlenen ikili dosya otomatik olarak SignPath'in güvenilir açık kaynak sertifikasıyla imzalanır.
  - Bu secret'lar henüz tanımlanmadıysa iş akışı otomatik olarak `CODESIGN_PFX_BASE64` veya CI üzerinde oluşturulan SHA-256 Authenticode sertifikası + DigiCert RFC 3161 zaman damgası ile imzalamaya devam eder (`WizFileUltra-CodeSigning.cer` ve `SHA256SUMS.txt` Release eklerinde sunulur).

### 🏛️ SignPath Foundation Kurulum Adımları (Proje Sahibi İçin)
1. [SignPath Open Source Başvuru Sayfası](https://signpath.org/apply) üzerinden başvuruyu gönderin (bu depo **MIT Lisansı**, herkese açık kaynak kod ve GitHub Actions `windows-latest` derleme hattı ile ön koşulları sağlar; GitHub ve SignPath hesaplarında 2FA/MFA açık olmalıdır).
2. Onay sonrası SignPath panelinde organizasyonunuzu oluşturun, GitHub deposunu (`said19605353gemini-cell/detayli-dosya-arama`) Trusted Build System olarak bağlayın ve `wizfile-ultra` proje slug'ı ile `release-signing` politikasını tanımlayın (Artifact Configuration: `WizFileUltra.exe`).
3. GitHub depo ayarlarından **Secrets** bölümüne `SIGNPATH_API_TOKEN` ve `SIGNPATH_ORGANIZATION_ID` ekleyin; sonraki her push/release otomatik olarak küresel güvenilir SignPath sertifikasıyla imzalanır.

*(SignPath Foundation onayı etkinleştirildiğinde aşağıdaki atıf satırını aktif kullanabilirsiniz: "Free code signing provided by SignPath.io, certificate by SignPath Foundation".)*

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
Bu proje [MIT Lisansı](LICENSE) altında açık kaynaklıdır.
