# Capturenito

Aplikasi screenshot sederhana untuk Windows 10 (2004+) / Windows 11 yang mirip Lightshot,
tapi **tidak terlihat saat share screen atau recording** (Teams, Zoom, Google Meet, Discord, OBS, Xbox Game Bar, Snipping Tool, dan lainnya).

Caranya: setiap jendela aplikasi (overlay seleksi, panel, notifikasi) memakai
`SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)`, sehingga Windows tidak menyertakannya di hasil capture.
Di layarmu jendela itu tetap tampil normal. Aplikasi ini juga tidak punya ikon di taskbar maupun tray.
Saat capture berjalan, kursor OS tetap dipertahankan sebagai panah biasa (crosshair dan indikator alat digambar di dalam overlay tersembunyi),
sehingga lawan bicara tidak melihat kursor berubah menjadi `+`, ikon resize, atau tangan.

## Download & Install

Unduh dari halaman [Releases](https://github.com/radjfauzi/capturenito/releases):

- **`Capturenito-Setup.exe` (Rekomendasi):** installer Windows per-user (tanpa hak Admin). Memasang ke `%LOCALAPPDATA%\Capturenito`, membuat shortcut Start Menu, opsi auto-start & Desktop shortcut, serta terdaftar di *Installed Apps / Add or Remove Programs* (Uninstall).
- **`Capturenito.exe` (Portable):** satu file exe yang bisa langsung dijalankan tanpa instalasi.

## Cara pakai

1. Jalankan `Capturenito.exe` (dari Start Menu atau langsung jalankan file portable). Notifikasi kecil muncul di pojok kanan bawah.
2. Tekan **PrintScreen** atau **Ctrl+Alt+X**, lalu drag untuk memilih area.
   Atau pakai **Quick Capture** tanpa overlay untuk langsung mengambil satu layar penuh di monitor tempat kursor berada:
   - **Ctrl+Alt+C**: langsung salin ke clipboard
   - **Ctrl+Alt+S**: langsung simpan ke `Pictures\Capturenito`
3. Anotasi dengan toolbar di samping seleksi: pena, garis, panah, kotak, marker, teks, warna, undo.
4. **Ctrl+C / Enter** untuk copy ke clipboard, **Ctrl+S** untuk simpan ke `Pictures\Capturenito`, dan **Esc** atau klik kanan untuk batal.

| Shortcut di overlay | Fungsi |
|---|---|
| Drag | Pilih area. Drag di dalam seleksi untuk menggeser, drag handle/tepi untuk resize |
| Ctrl+A | Seleksi satu layar penuh (monitor di bawah kursor) |
| Panah / Ctrl+Panah | Geser seleksi 1 px / 10 px |
| Shift+Panah | Ubah ukuran seleksi |
| Ctrl+Z | Undo anotasi |
| Teks | Enter untuk selesai, Shift+Enter untuk baris baru, Ctrl+V untuk paste |

**Panel:** jalankan `Capturenito.exe` sekali lagi saat aplikasi sudah aktif. Di panel bisa capture, buka folder,
edit pengaturan, aktifkan "jalankan saat Windows start", dan keluar.
**Keluar dari command line:** `Capturenito.exe --exit`

## Pengaturan

File: `%APPDATA%\Capturenito\settings.ini`

```ini
Hotkeys=PrintScreen, Ctrl+Alt+X
QuickCopyHotkeys=Ctrl+Alt+C
QuickSaveHotkeys=Ctrl+Alt+S
SaveFolder=C:\Users\<kamu>\Pictures\Capturenito
ImageFormat=png        ; atau jpg
```

Kosongkan `QuickCopyHotkeys=` atau `QuickSaveHotkeys=` jika ingin menonaktifkan quick capture.
Setelah file diubah, klik **Muat ulang pengaturan** di panel.

**PrintScreen di Windows 11:** secara default tombol PrintScreen membuka Snipping Tool.
Kalau begitu, matikan *Settings > Accessibility > Keyboard > Use the Print screen key to open screen capture*,
atau klik tombol yang muncul di panel.

## Build

Tidak butuh Visual Studio atau .NET SDK. Cukup jalankan:

```
build.cmd
```

Script ini memakai compiler C# bawaan Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, .NET Framework 4.8)
dan menghasilkan `bin\Capturenito.exe` serta `bin\Capturenito-Setup.exe`.

Build tes yang **sengaja dibuat terlihat** di screenshot (untuk mengetes UI secara otomatis) bisa dibuat dengan
menambahkan `/define:VISIBLE_FOR_TESTING` ke perintah csc. Jangan pakai build ini untuk penggunaan sehari-hari.

## Batasan

- Hanya menyembunyikan jendela milik aplikasi ini. Notepad atau Explorer yang dibuka dari panel tetap terlihat.
- Kamera atau capture card hardware yang merekam monitor secara fisik tetap bisa melihat layar.
- Error dicatat di `%APPDATA%\Capturenito\error.log`.

## Struktur

```
src/Program.cs     entry point, single instance, --exit
src/AppMain.cs     hotkey global, ambil screenshot, buka overlay/panel
src/Overlay.cs     overlay seleksi + anotasi + copy/save (gaya Lightshot)
src/PanelForm.cs   panel pengaturan
src/Toast.cs       notifikasi kecil
src/Settings.cs    settings.ini, startup registry, parser hotkey
src/Native.cs      Win32 interop + NativeSurface (BitBlt/AlphaBlend/DWM)
src/app.manifest   Per-Monitor DPI aware V2
installer/Setup.cs Windows setup installer/uninstaller (Capturenito-Setup.exe)
```
