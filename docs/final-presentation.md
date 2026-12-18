# Omnia · Presentasi Proyek Akhir

**Sinkronkan clipboard antar perangkat Anda.**

**Rekayasa Perangkat Lunak · 2026**

---

## 1. Masalah dan pengguna sasaran

- Memindahkan teks pendek (URL, alamat, potongan kode) antar perangkat sendiri masih merepotkan.
- Solusi umum: email ke diri sendiri, chat, atau aplikasi catatan. Butuh akun tambahan, langkah manual, dan sering basi.
- Banyak alat clipboard sync memerlukan pairing, hanya satu OS, atau lewat cloud pihak ketiga.
- **Pengguna sasaran:** satu orang dengan dua perangkat atau lebih; self-hoster yang ingin relay di hardware sendiri; tim kecil atau keluarga dengan akun terisolasi.
- **Omnia:** akun dipakai sebagai kanal sinkronisasi. Tanpa pairing, real-time, dan bisa di-host sendiri.

**Catatan pembicara:** mulai dari kebiasaan sehari-hari: copy di laptop, lalu butuh di ponsel. Tekankan bahwa Omnia tidak butuh pairing dan bisa di-host di server sendiri.

---

## 2. Fitur yang selesai vs target awal

| Target MVP | Status |
| --- | --- |
| Akun email/password, JWT + refresh token berputar | Selesai |
| Daftar klip real-time antar perangkat (SignalR) | Selesai |
| Buat, copy, hapus klip; validasi input kosong | Selesai |
| Sinkronisasi clipboard OS dua arah | Desktop: penuh; Android: best-effort; iOS/Browser: manual |
| Vault lock (Windows Hello / fingerprint) | Selesai dan terverifikasi |
| Toggle pause yang tersimpan | Selesai |
| Cache baca terenkripsi + cold start offline | Selesai |
| Self-hosted: PostgreSQL, migrasi, health check | Selesai |

**Di luar lingkup v1.0:** file, gambar, rich text, enkripsi end-to-end, tulis offline, multi-instance, reset password, distribusi store. Klip berupa teks murni, maksimal 8 KiB.

**Catatan pembicara:** sebutkan bahwa batasan ini keputusan lingkup. Klip berupa teks murni, maksimal 8 KiB; sinkronisasi clipboard OS berbeda antar platform.

---

## 3. Arsitektur aplikasi

```mermaid
flowchart LR
  subgraph Clients[Clients]
    direction TB
    D[Desktop Avalonia]
    A[Android Avalonia]
    I[iOS Avalonia]
    W[Browser WASM]
  end
  D --> N[nginx atau tunnel]
  A --> N
  I --> N
  W --> N
  N --> API[ASP.NET Core API]
  API --> DB[(PostgreSQL 17)]
  API --> H[SignalR hub]
  H -. realtime .-> N
```

Semua klien ada di sisi kiri. SignalR mengirim update melalui tunnel ke klien.

- Klien Avalonia (Desktop, Android, Browser) memakai satu pustaka UI/MVVM bersama.
- API ASP.NET Core menangani auth JWT, CRUD klip, dan hub SignalR.
- PostgreSQL 17 menyimpan user, refresh token, dan klip; migrasi dijalankan job terpisah.
- nginx menyajikan klien browser dan mem-proxy `/auth`, `/clips`, `/hubs` pada origin yang sama.
- SignalR mengirim klip baru atau penghapusan ke semua koneksi akun; reconnect mengambil ulang halaman.
- Klien menyimpan sesi dan cache baca terenkripsi; server tetap otoritatif.

**Catatan pembicara:** tunjuk alur dari kiri ke kanan: klien, tunnel, API, PostgreSQL, lalu SignalR.

**Catatan Q&A:** "Kenapa Avalonia, bukan Flutter/React Native?" Instruksi awalnya Flutter atau React Native, dan kami memilih Avalonia dengan sadar. Alasan pertama, tim dan API sudah di .NET: klien, API, dan tes memakai C# dan kontrak yang sama, jadi tidak ada dua toolchain. Alasan kedua, fokus kami seimbang antara desktop dan mobile. Avalonia memberi desktop native, Android, dan browser dari satu codebase; Flutter dan React Native lebih kuat di mobile, tetapi desktop dan web butuh lapisan tambahan. Tradeoff-nya: ekosistem mobile Flutter/RN lebih matang, Avalonia Android/iOS lebih baru, iOS belum kami uji, dan APK sekitar 49 MB. Untuk produksi mobile-first, Flutter/RN lebih aman; untuk proyek dengan desktop dan API .NET, Avalonia lebih masuk akal.

---

## 4. Demo langsung

**Satu akun di tiga klien.** URL demo: `https://lead-combines-sees-criterion.trycloudflare.com` (Cloudflare quick tunnel, HTTPS tanpa interstitial).

Akun demo: `cf-e2e-1797516703@example.com` / `correct-horse-battery-staple`.

1. **Masuk** di Android (emulator atau HP), lalu workspace muncul dengan status **Live**.
2. **Kirim klip** dari Android; klip muncul di Desktop dan browser tanpa refresh.
3. **Tap klip** di Android untuk menyalin, lalu tempel di aplikasi lain.
4. **Swipe kiri** klip untuk menghapusnya di semua klien.
5. **Account → Back to clips** untuk kembali ke workspace tanpa logout.
6. **Kirim input kosong**; validasi muncul inline dan tidak ada klip baru.

**Fallback:** kalau tunnel mati, gunakan `adb reverse tcp:8080 tcp:8080` dengan API lokal dan APK default, atau tampilkan rekaman/screenshot.

**Catatan pembicara:** jangan menunggu terlalu lama. Kalau jaringan lambat, lanjut ke slide berikutnya dan kembali ke demo.

---

## 5. Respons terhadap kegagalan

- **Input kosong:** tombol Send tidak membuat klip. Muncul "Type a clip before sending." di klien dan validasi server.
- **Server tidak terjangkau:** notifikasi "Could not reach the server" dengan **Try again**; form tetap bisa dipakai.
- **Sesi kedaluwarsa:** kembali ke login dengan pesan "Session expired".
- **Koneksi hub putus:** status **Reconnecting**; setelah pulih, daftar diambil ulang.
- **Cache rusak atau terpotong:** cache dihapus dan diabaikan; aplikasi tetap jalan.

**Catatan pembicara:** tunjukkan satu kegagalan saja, misalnya input kosong, lalu sebutkan yang lain.

---

## 6. Pengujian

| Lapisan | Hasil |
| --- | --- |
| Unit test klien | **257 passed, 0 failed** |
| Unit/integration test API | **109 passed, 0 failed** |
| **Total unit test** | **366 passed, 0 failed** |
| Desktop UI E2E (API + PostgreSQL nyata) | **8 passed, 0 failed** |
| Android smoke E2E (emulator) | **PASS** pada APK release-signed tunnel |
| Cloudflare E2E (web, Android, desktop) | **PASS**: sign-in, sync real-time, validasi input |
| Biometrik (fingerprint Android, Windows Hello) | **PASS**: lock, unlock, auto-lock |
| Sinkronisasi Desktop ↔ Android | **Manual PASS** dua arah |

- Unit test fokus aturan bisnis: auth, user scoping, duplikat berurutan, debounce/coalesce, echo suppression, pause, cache, reconnect.
- E2E desktop menjalankan UI Avalonia nyata terhadap API dan PostgreSQL nyata.
- Android E2E: register → workspace → buat klip terlihat di UI.
- CI: build, unit test, API test (Testcontainers), Docker context, desktop E2E; workflow Android manual.

**Catatan pembicara:** angka harus persis: 257 tes klien, 109 tes API, total 366 unit test. E2E dihitung terpisah.

---

## 7. UAT: temuan penting dan tindak lanjut

**Temuan:** saat pengujian manual Desktop, klip dari perangkat lain muncul di daftar, tetapi tidak masuk ke clipboard OS.

**Akar masalah:** penulisan clipboard berjalan di thread callback SignalR; clipboard Avalonia hanya boleh diakses di UI thread. Penulisan gagal diam-diam karena exception ditelan.

**Perbaikan:** `AvaloniaClipboardService` memarshal baca/tulis ke `Dispatcher.UIThread`; ditambahkan fast path saat window belum terpasang.

**Verifikasi ulang:** kedua arah diuji langsung: `Set-Clipboard` → klip di server; `POST /clips` → teks muncul di clipboard OS.

**Tindak lanjut / keterbatasan:** UAT masih internal; belum ada pengguna eksternal. Temuan seperti ini bisa lolos dari unit test karena fake clipboard, jadi pengujian manual dengan OS clipboard nyata perlu masuk checklist rilis.

**Catatan pembicara:** ini contoh proses engineering: bug ditemukan lewat pengujian manual, diperbaiki, dan diverifikasi ulang.

---

## 8. Keamanan & hardening

- **Vault lock:** fingerprint Android dan Windows Hello; Lock now; auto-lock saat app ke background atau window deactivated; layar terkunci tanpa fallback. Terverifikasi: lock, unlock, auto-lock, restart.
- **Token & cache:** DPAPI / AES-GCM; token store pulih dari file basi atau rusak; cache baca terenkripsi; server tetap otoritatif. Terverifikasi: corrupt token/key test (257 client tests).
- **Web:** CSP + HSTS; importmap diizinkan lewat SHA-256; script refresh hash; nginx same-origin proxy. Terverifikasi: login dan workspace via Cloudflare.
- **APK & supply chain:** release-signed v1+v2+v3; APK submission terpisah dari tunnel APK; SBOM + Trivy di CI; OWASP/threat model docs.
- **Risiko tersisa:** TLS quick tunnel berakhir di edge Cloudflare. Untuk produksi, pakai named tunnel dengan access control atau TLS self-hosted.

---

## 9. Status dan langkah berikutnya

- **Selesai:** MVP teks, real-time sync, clipboard Desktop/Android, cache offline, deployment privat + Cloudflare HTTPS, APK release-signed, vault lock fingerprint/Windows Hello, E2E tiga klien.
- **Terbuka:** rekaman `demo.mp4`, UAT pengguna eksternal, dukungan file/gambar (di luar lingkup), enkripsi end-to-end.
- **Pelajaran:** pisahkan lapisan UI/OS dari logika; uji jalur clipboard dengan OS nyata; server tetap otoritatif; E2E menemukan bug yang unit test lewatkan.

**Catatan pembicara:** tutup dengan satu kalimat: "Omnia memindahkan teks antar perangkat Anda tanpa pairing, dalam hitungan detik, dan bisa Anda host sendiri."
