# Omnia — Presentasi Proyek Akhir

**Rekayasa Perangkat Lunak · 2026**

---

## 1. Masalah dan pengguna sasaran

- Memindahkan teks pendek (URL, alamat, potongan kode) antar perangkat sendiri masih merepotkan.
- Solusi umum: email ke diri sendiri, chat, atau aplikasi catatan — akun tambahan, langkah manual, sering basi.
- Banyak alat clipboard sync memerlukan pairing, hanya satu OS, atau lewat cloud pihak ketiga.
- **Pengguna sasaran:** satu orang dengan dua perangkat atau lebih; self-hoster yang ingin relay di hardware sendiri; tim kecil/keluarga dengan akun terisolasi.
- **Omnia:** akun adalah kanal sinkronisasi — tanpa pairing, real-time, bisa di-host sendiri.

**Catatan pembicara:** mulai dari kebiasaan nyata — copy di laptop, butuh di ponsel. Tekankan "tanpa pairing" dan "self-hosted".

---

## 2. Fitur yang selesai vs target awal

| Target MVP | Status |
|---|---|
| Akun email/password, JWT + refresh token berputar | Selesai |
| Daftar klip real-time antar perangkat (SignalR) | Selesai |
| Buat, copy, hapus klip; validasi input kosong | Selesai |
| Sinkronisasi clipboard OS dua arah | Desktop: penuh; Android: best-effort; iOS/Browser: manual |
| Vault lock (Windows Hello / fingerprint) | Selesai: toggle di Account, layar terkunci, unlock biometrik |
| Toggle pause yang tersimpan | Selesai |
| Cache baca terenkripsi + cold start offline | Selesai |
| Self-hosted: PostgreSQL, migrasi, health check | Selesai |

**Di luar lingkup v1.0:** file/gambar/rich text, enkripsi end-to-end, tulis offline, multi-instance, reset password, distribusi store. Klip **teks murni**, maksimum 8 KiB.

**Catatan pembicara:** sebutkan bahwa batasan ini keputusan lingkup, bukan bug — dan alasannya (fokus pada sinkronisasi teks yang andal).

---

## 3. Arsitektur aplikasi

```mermaid
flowchart LR
  D[Desktop Avalonia] --> N[nginx atau tunnel]
  A[Android Avalonia] --> N
  I[iOS Avalonia] --> N
  W[Browser WASM] --> N
  N --> API[ASP.NET Core API]
  API --> DB[(PostgreSQL 17)]
  API --> H[SignalR hub]
  H --> D
  H --> A
  H --> I
  H --> W
```

- Klien Avalonia (Desktop, Android, Browser) memakai satu pustaka UI/MVVM bersama.
- API ASP.NET Core menangani auth JWT, CRUD klip, dan hub SignalR.
- PostgreSQL menyimpan user, refresh token, dan klip; migrasi dijalankan job terpisah.
- nginx menyajikan klien browser dan mem-proxy `/auth`, `/clips`, `/hubs` pada origin yang sama.
- SignalR mem-broadcast klip baru/hapus ke semua koneksi milik akun; reconnect mengambil ulang halaman terbaru.
- Klien menyimpan sesi dan cache baca terenkripsi; server tetap otoritatif.

**Catatan pembicara:** tunjuk satu alur: UI → API → PostgreSQL → broadcast SignalR → UI perangkat lain.

---

## 4. Demo langsung

**Satu akun di tiga klien.** URL demo hari ini: `https://omcfn-173-254-205-77.free.pinggy.net` (klik **Enter site** sekali di browser).

1. **Daftar** di Android (emulator/HP) → workspace muncul dengan status **Live**.
2. **Kirim klip** dari Android → muncul di Desktop dan browser tanpa refresh.
3. **Tap klip** di Android → tersalin ke clipboard; tempel untuk membuktikan.
4. **Swipe kiri** klip → terhapus di semua klien.
5. **Account → Back to clips** → kembali ke workspace tanpa logout.
6. **Kirim input kosong** → pesan validasi inline; tidak ada klip baru.

**Fallback:** jika tunnel mati, gunakan `adb reverse tcp:8080 tcp:8080` dengan API lokal dan APK default, atau tunjukkan rekaman/screenshot.

**Catatan pembicara:** jangan menunggu terlalu lama; jika jaringan lambat, lanjut ke slide berikutnya dan kembali ke demo.

---

## 5. Respons terhadap kegagalan

- **Input kosong:** tombol Send tidak membuat klip; muncul "Type a clip before sending." di klien dan validasi server.
- **Server tidak terjangkau:** notifikasi "Could not reach the server" dengan **Try again**; form tetap bisa dipakai.
- **Sesi kedaluwarsa:** kembali ke login dengan pesan "Session expired".
- **Koneksi hub putus:** status **Reconnecting**; setelah pulih, daftar diambil ulang.
- **Cache rusak/terpotong:** cache dihapus dan diabaikan, bukan crash.

**Catatan pembicara:** tunjukkan satu kegagalan saja (input kosong paling cepat), lalu sebutkan yang lain.

---

## 6. Pengujian

| Lapisan | Hasil |
|---|---|
| Unit test klien | **254 passed, 0 failed** |
| Unit/integration test API | **109 passed, 0 failed** |
| **Total unit test** | **363 passed, 0 failed** |
| Desktop UI E2E (API + PostgreSQL nyata) | **8 passed, 0 failed** |
| Android smoke E2E (emulator) | **PASS** pada APK `79f2366f…` |
| Sinkronisasi Desktop ↔ Android | **Manual PASS** dua arah |

- Unit test fokus aturan bisnis: auth, user scoping, duplikat berurutan, debounce/coalesce, echo suppression, pause, cache, reconnect.
- E2E desktop menjalankan UI Avalonia nyata terhadap API dan PostgreSQL nyata.
- Android E2E: register → workspace → buat klip terlihat di UI.
- CI: build, unit test, API test (Testcontainers), Docker context, desktop E2E; workflow Android manual.

**Catatan pembicara:** angka harus persis; sebutkan bahwa 363 adalah unit test, E2E terpisah.

---

## 7. UAT: temuan penting dan tindak lanjut

**Temuan:** saat pengujian manual Desktop, klip dari perangkat lain **muncul di daftar** tetapi **tidak masuk ke clipboard OS**.

**Akar masalah:** penulisan clipboard berjalan di thread callback SignalR; clipboard Avalonia hanya boleh diakses di UI thread. Penulisan gagal diam-diam (exception ditelan).

**Perbaikan:** `AvaloniaClipboardService` memarshal baca/tulis ke `Dispatcher.UIThread`; ditambahkan fast path saat window belum terpasang.

**Verifikasi ulang:** kedua arah diuji langsung — `Set-Clipboard` → klip di server; `POST /clips` → teks muncul di clipboard OS.

**Tindak lanjut / keterbatasan:** UAT masih internal (belum ada pengguna eksternal). Dampaknya: temuan seperti ini bisa lolos dari unit test karena fake clipboard; pengujian manual dengan OS clipboard nyata perlu masuk checklist rilis.

**Catatan pembicara:** ini bukti proses engineering — bug nyata ditemukan, diperbaiki, dan diverifikasi, bukan hanya demo happy path.

---

## 8. Status dan langkah berikutnya

- **Selesai:** MVP teks, real-time sync, clipboard Desktop/Android, cache offline, deployment privat + tunnel HTTPS, APK terverifikasi.
- **Terbuka:** rekaman `demo.mp4`, UAT pengguna eksternal, dukungan file/gambar (di luar lingkup), enkripsi end-to-end.
- **Pelajaran:** pisahkan lapisan UI/OS dari logika; uji jalur clipboard dengan OS nyata; jaga server tetap otoritatif.

**Catatan pembicara:** tutup dengan satu kalimat: "Omnia memindahkan teks antar perangkat sendiri dalam hitungan detik, tanpa pairing, dan bisa di-host sendiri."
