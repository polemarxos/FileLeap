<p align="center"><img src="docs/icon-256.png" width="128" alt="FileLeap"></p>

# FileLeap

**Ελληνικά** · [English](#english)

Στέλνει αρχεία και φακέλους ανάμεσα σε **Windows** και **Android** μέσω Wi-Fi, και προς τις δύο κατευθύνσεις. Χωρίς Bluetooth, καλώδιο, λογαριασμό ή ίντερνετ.

![Το παράθυρο στα Windows](docs/windows-main-el.png)

<p><img src="docs/android-home-el.png" width="200" alt="Αρχική στο κινητό"> <img src="docs/android-add-el.png" width="200" alt="Προσθήκη συσκευής"> <img src="docs/android-share-el.png" width="200" alt="Αποστολή από άλλη εφαρμογή"> <img src="docs/android-settings-el.png" width="200" alt="Ρυθμίσεις"></p>

<img src="docs/windows-settings-el.png" width="420" alt="Ρυθμίσεις στα Windows">

## Πώς δουλεύει

1. Ανοίγεις το FileLeap στον υπολογιστή και στο κινητό, στο ίδιο Wi-Fi (ή με τον υπολογιστή στο hotspot του κινητού).
2. Αν το κινητό δεν έχει το FileLeap, πάτα στον υπολογιστή **Εγκατάσταση σε Android** και σκάναρε το QR με την κάμερα. Αν λείπει από τον υπολογιστή, άνοιξε εκεί το [polemarxos.github.io/app/fileleap](https://polemarxos.github.io/app/fileleap/).
3. Στον υπολογιστή πατάς **Προσθήκη συσκευής** και σκανάρεις το QR με το FileLeap του κινητού. Γίνεται μία φορά.
4. Μετά στέλνεις:
   - **Από Windows:** σέρνεις αρχεία στο παράθυρο, ή δεξί κλικ > **Αποστολή με FileLeap** (στα Windows 11 μέσα στο «Εμφάνιση περισσότερων επιλογών»).
   - **Από Android:** Κοινοποίηση > FileLeap από όποια εφαρμογή θέλεις, ή μέσα από το FileLeap.

## Τι κάνει

- Αρχεία κάθε είδους και μεγέθους, και ολόκληροι φάκελοι
- Αν χαθεί το Wi-Fi στη μέση, συνεχίζει από εκεί που έμεινε
- Διαλέγεις εσύ σε ποιον φάκελο μπαίνουν όσα λαμβάνεις, και στα δύο
- Ξεκινά με τα Windows, αν το θέλεις, κρυμμένο δίπλα στο ρολόι
- Λαμβάνει και με κλειστή την εφαρμογή στο κινητό (μπορείς να το σβήσεις)
- Δεν αντικαθιστά ποτέ αρχείο που υπάρχει: το νέο παίρνει άλλο όνομα
- Και ανάμεσα σε δύο κινητά ή δύο υπολογιστές
- Ελληνικά και αγγλικά, και ενημερώνεται από μέσα

## Ασφάλεια

- Όλα ταξιδεύουν κρυπτογραφημένα (ECDH P-256, AES-256-GCM) απευθείας από τη μία συσκευή στην άλλη.
- Στέλνουν μόνο συσκευές που έχεις συνδέσει εσύ. Το κλειδί κάθε συσκευής μένει σε αυτήν: στο Android στο Keystore, στα Windows κρυπτογραφημένο για τον χρήστη.
- Το QR ισχύει για μία χρήση. Χωρίς κάμερα, και οι δύο οθόνες δείχνουν τον ίδιο εξαψήφιο κωδικό και επιβεβαιώνεις και στις δύο.
- Δέχεται συνδέσεις μόνο από το τοπικό δίκτυο.
- Τα ονόματα των αρχείων ελέγχονται, ώστε τίποτα να μη γραφτεί έξω από τον φάκελό σου. Για προγράμματα που λαμβάνεις, τα Windows ρωτούν πριν τα ανοίξουν.
- Οι ενημερώσεις εγκαθίστανται μόνο αν έχουν έγκυρη ψηφιακή υπογραφή.

## Αν οι συσκευές δεν βρίσκονται

- Να είναι στο ίδιο Wi-Fi, όχι σε «δίκτυο επισκεπτών».
- Σε κινητό Xiaomi, Redmi ή POCO, άνοιξε την **Αυτόματη εκκίνηση** για το FileLeap (υπάρχει κουμπί στις Ρυθμίσεις).
- Με VPN στο κινητό, βάλε το FileLeap στις εξαιρέσεις του.
- Στις Ρυθμίσεις στα Windows, στο Τείχος προστασίας, πάτα **Να επιτρέπεται**.

## Λήψη

[Τελευταία έκδοση](https://github.com/polemarxos/FileLeap/releases/latest): `FileLeap-Setup` ή `FileLeap-win-x64.zip` (φορητό) για Windows 10 και 11, `FileLeap.apk` για Android 10 και νεότερα.

---

## English

Sends files and folders between **Windows** and **Android** over Wi-Fi, both ways. No Bluetooth, cable, account or internet.

![The window on Windows](docs/windows-main-en.png)

<p><img src="docs/android-home-en.png" width="200" alt="Home on the phone"> <img src="docs/android-add-en.png" width="200" alt="Add device"> <img src="docs/android-share-en.png" width="200" alt="Send from another app"> <img src="docs/android-settings-en.png" width="200" alt="Settings"></p>

1. Open FileLeap on the PC and the phone, on the same Wi-Fi (or with the PC on the phone's hotspot).
2. On the PC choose **Add device** and scan the QR code with FileLeap on the phone. This is done once.
3. Then send. From Windows: drop files on the window, or right-click > **Send with FileLeap** (on Windows 11 under "Show more options"). From Android: Share > FileLeap in any app, or from inside FileLeap.

If the Wi-Fi drops, a transfer continues from where it stopped. You choose the folder for received files on both. FileLeap can start with Windows, hidden next to the clock. No FileLeap on the phone yet? **Install on Android** on the PC shows a QR code that downloads it. Not on the PC yet? Open [polemarxos.github.io/en/app/fileleap](https://polemarxos.github.io/en/app/fileleap/) there. Existing files are never replaced.

**Security:** everything is encrypted (ECDH P-256, AES-256-GCM) and goes straight from one device to the other. Only devices you have connected can send. A QR code works once; without a camera, both screens show the same six digits and you confirm on both. Only the local network is accepted, file names are checked so that nothing is written outside your folder, and updates need a valid signature.

**Download:** [latest release](https://github.com/polemarxos/FileLeap/releases/latest). Windows 10 and 11, Android 10 and later.

## Build

Windows: `dotnet build FileLeap` (.NET 10). Tests: `dotnet test tests/FileLeap.Tests`. Android: `cd android && ./gradlew :app:assembleDebug`. Both apps speak the same protocol; `interop/` runs the Windows code against the Android app in the tests.

[MIT](LICENSE)
