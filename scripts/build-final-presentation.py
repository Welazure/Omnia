#!/usr/bin/env python3
"""Build docs/final-presentation.pptx from the Omnia final presentation content.

Run: py -3 scripts/build-final-presentation.py
Requires: python-pptx, Pillow.
"""
import sys
from pathlib import Path

from PIL import Image
from pptx import Presentation
from pptx.dml.color import RGBColor
from pptx.enum.dml import MSO_LINE_DASH_STYLE
from pptx.enum.shapes import MSO_CONNECTOR, MSO_SHAPE
from pptx.enum.text import MSO_ANCHOR, PP_ALIGN
from pptx.oxml.ns import qn
from pptx.util import Inches, Pt

ROOT = Path(__file__).resolve().parent.parent
OUT = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "docs" / "final-presentation.pptx"
SHOT_SRC = ROOT / "artifacts" / "cf-web-with-desktop-clip.png"
SHOT = ROOT / "artifacts" / "deck-web.png"

BG = RGBColor(0x0B, 0x0D, 0x12)
SURFACE = RGBColor(0x13, 0x17, 0x20)
SURFACE2 = RGBColor(0x17, 0x1C, 0x27)
SURFACE3 = RGBColor(0x10, 0x14, 0x1C)
BORDER = RGBColor(0x27, 0x2F, 0x3D)
TEXT = RGBColor(0xF4, 0xF6, 0xFA)
MUTED = RGBColor(0x93, 0x9E, 0xAF)
DIM = RGBColor(0x6B, 0x76, 0x88)
ACCENT = RGBColor(0x7C, 0x9C, 0xFF)
ACCENT_DARK = RGBColor(0x14, 0x1B, 0x2C)
GREEN = RGBColor(0x34, 0xD3, 0x99)
AMBER = RGBColor(0xFB, 0xBF, 0x24)
RED = RGBColor(0xF8, 0x71, 0x71)
CYAN = RGBColor(0x22, 0xD3, 0xEE)

FONT = "Segoe UI"
MONO = "Consolas"


def add_text(slide, x, y, w, h, text, size=14, color=TEXT, bold=False, font=FONT,
             align=PP_ALIGN.LEFT, anchor=MSO_ANCHOR.TOP, line_spacing=1.0, space_after=0):
    box = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = box.text_frame
    tf.word_wrap = True
    tf.margin_left = 0
    tf.margin_right = 0
    tf.margin_top = 0
    tf.margin_bottom = 0
    tf.vertical_anchor = anchor
    for i, line in enumerate(text.split("\n")):
        p = tf.paragraphs[0] if i == 0 else tf.add_paragraph()
        p.alignment = align
        p.line_spacing = line_spacing
        if space_after:
            p.space_after = Pt(space_after)
        r = p.add_run()
        r.text = line
        r.font.size = Pt(size)
        r.font.bold = bold
        r.font.name = font
        r.font.color.rgb = color
    return box


def add_runs(slide, x, y, w, h, runs, size=12, color=TEXT, font=FONT, line_spacing=1.0):
    box = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = box.text_frame
    tf.word_wrap = True
    tf.margin_left = 0
    tf.margin_right = 0
    tf.margin_top = 0
    tf.margin_bottom = 0
    p = tf.paragraphs[0]
    p.line_spacing = line_spacing
    for text, bold, run_color in runs:
        r = p.add_run()
        r.text = text
        r.font.size = Pt(size)
        r.font.bold = bold
        r.font.name = font
        r.font.color.rgb = run_color or color
    return box


def add_card(slide, x, y, w, h, fill=SURFACE, line=BORDER, radius=0.12, line_width=0.75):
    shape = slide.shapes.add_shape(
        MSO_SHAPE.ROUNDED_RECTANGLE, Inches(x), Inches(y), Inches(w), Inches(h))
    shape.adjustments[0] = radius
    shape.fill.solid()
    shape.fill.fore_color.rgb = fill
    shape.line.color.rgb = line
    shape.line.width = Pt(line_width)
    shape.shadow.inherit = False
    return shape


def add_line(slide, x1, y1, x2, y2, color=BORDER, width=1.5, dashed=False):
    conn = slide.shapes.add_connector(
        MSO_CONNECTOR.STRAIGHT, Inches(x1), Inches(y1), Inches(x2), Inches(y2))
    conn.line.color.rgb = color
    conn.line.width = Pt(width)
    if dashed:
        conn.line.dash_style = MSO_LINE_DASH_STYLE.DASH
    return conn


def add_arrow(slide, x1, y1, x2, y2, color=BORDER, width=1.5, dashed=False):
    conn = add_line(slide, x1, y1, x2, y2, color, width, dashed)
    ln = conn.line._get_or_add_ln()
    ln.append(ln.makeelement(qn("a:tailEnd"), {"type": "triangle", "w": "med", "len": "med"}))
    return conn


def add_bullets(slide, x, y, w, h, items, size=12, color=TEXT, bullet_color=ACCENT,
                line_spacing=1.08, space_after=5):
    box = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = box.text_frame
    tf.word_wrap = True
    tf.margin_left = 0
    tf.margin_right = 0
    tf.margin_top = 0
    tf.margin_bottom = 0
    for i, item in enumerate(items):
        p = tf.paragraphs[0] if i == 0 else tf.add_paragraph()
        p.line_spacing = line_spacing
        p.space_after = Pt(space_after)
        r = p.add_run()
        r.text = "•  "
        r.font.size = Pt(size)
        r.font.name = FONT
        r.font.bold = True
        r.font.color.rgb = bullet_color
        r2 = p.add_run()
        r2.text = item
        r2.font.size = Pt(size)
        r2.font.name = FONT
        r2.font.color.rgb = color
    return box


def new_slide(prs):
    s = prs.slides.add_slide(prs.slide_layouts[6])
    s.background.fill.solid()
    s.background.fill.fore_color.rgb = BG
    return s


def add_header(slide, kicker, title, subtitle=None):
    add_text(slide, 0.62, 0.42, 11.5, 0.28, kicker.upper(), 10, ACCENT, bold=True)
    add_text(slide, 0.6, 0.68, 12.1, 0.62, title, 29, TEXT, bold=True, line_spacing=0.95)
    bar = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0.62), Inches(1.33), Inches(0.55), Inches(0.05))
    bar.fill.solid()
    bar.fill.fore_color.rgb = ACCENT
    bar.line.fill.background()
    bar.shadow.inherit = False
    if subtitle:
        add_text(slide, 0.62, 1.43, 12.0, 0.3, subtitle, 12, MUTED)


def add_footer(slide, number):
    line = slide.shapes.add_shape(
        MSO_SHAPE.RECTANGLE, Inches(0.6), Inches(6.98), Inches(12.13), Inches(0.008))
    line.fill.solid()
    line.fill.fore_color.rgb = RGBColor(0x22, 0x29, 0x36)
    line.line.fill.background()
    line.shadow.inherit = False
    add_text(slide, 0.6, 7.1, 8, 0.2, "Omnia · Presentasi Proyek Akhir · 2026", 8.5, DIM)
    add_text(slide, 11.9, 7.1, 0.8, 0.2, f"{number:02d}", 8.5, DIM, align=PP_ALIGN.RIGHT)


def add_box(slide, x, y, w, h, title, sub=None, title_size=12.5):
    add_card(slide, x, y, w, h, fill=SURFACE2, line=BORDER, radius=0.12)
    if sub is None:
        add_text(slide, x + 0.1, y, w - 0.2, h, title, title_size, TEXT, bold=True,
                 align=PP_ALIGN.CENTER, anchor=MSO_ANCHOR.MIDDLE)
    else:
        add_text(slide, x + 0.1, y + 0.1, w - 0.2, 0.32, title, title_size, TEXT, bold=True,
                 align=PP_ALIGN.CENTER)
        add_text(slide, x + 0.1, y + 0.42, w - 0.2, 0.24, sub, 8.5, MUTED, align=PP_ALIGN.CENTER)


def add_chip(slide, x, y, w, h, text, fg, line=None, fill=SURFACE2):
    add_card(slide, x, y, w, h, fill=fill, line=line or BORDER, radius=0.5, line_width=0.75)
    add_text(slide, x, y, w, h, text, 9, fg, bold=True, align=PP_ALIGN.CENTER, anchor=MSO_ANCHOR.MIDDLE)


def add_numbered_step(slide, x, y, n, runs, size=11.5):
    circle = slide.shapes.add_shape(MSO_SHAPE.OVAL, Inches(x), Inches(y + 0.02), Inches(0.27), Inches(0.27))
    circle.fill.solid()
    circle.fill.fore_color.rgb = ACCENT
    circle.line.fill.background()
    circle.shadow.inherit = False
    add_text(slide, x, y + 0.02, 0.27, 0.27, str(n), 9.5, BG, bold=True,
             align=PP_ALIGN.CENTER, anchor=MSO_ANCHOR.MIDDLE)
    add_runs(slide, x + 0.4, y - 0.01, 7.2, 0.42, runs, size=size)


NOTES = {
    1: "Mulai dari kebiasaan sehari-hari: copy di laptop, lalu butuh di ponsel. Tekankan bahwa Omnia tidak butuh pairing dan bisa di-host di server sendiri.",
    2: "Sebutkan pengguna sasaran: satu orang dengan beberapa perangkat, self-hoster, dan tim kecil atau keluarga. Akun dipakai sebagai kanal sinkronisasi.",
    3: "Sebutkan bahwa batasan ini keputusan lingkup. Klip berupa teks murni, maksimal 8 KiB; sinkronisasi clipboard OS berbeda antar platform.",
    4: """Tunjuk alur dari kiri ke kanan: klien, tunnel, API, PostgreSQL, lalu SignalR. Semua klien ada di kiri.

Jika ditanya kenapa Avalonia: instruksi awalnya Flutter atau React Native, dan kami memilih Avalonia dengan sadar. Alasan pertama, tim dan API sudah di .NET: klien, API, dan tes memakai C# dan kontrak yang sama, jadi tidak ada dua toolchain. Alasan kedua, fokus kami seimbang antara desktop dan mobile. Avalonia memberi desktop native, Android, dan browser dari satu codebase; Flutter dan React Native lebih kuat di mobile, tetapi desktop dan web butuh lapisan tambahan. Tradeoff-nya: ekosistem mobile Flutter/RN lebih matang, Avalonia Android/iOS lebih baru, iOS belum kami uji, dan APK sekitar 49 MB. Untuk produksi mobile-first, Flutter/RN lebih aman; untuk proyek dengan desktop dan API .NET, Avalonia lebih masuk akal.""",
    5: "Jangan menunggu terlalu lama. Kalau jaringan lambat, lanjut ke slide berikutnya dan kembali ke demo.",
    6: "Tunjukkan satu kegagalan saja, misalnya input kosong, lalu sebutkan yang lain.",
    7: "Angka harus persis: 257 tes klien, 109 tes API, total 366 unit test. E2E dihitung terpisah.",
    8: "Ini contoh proses engineering: bug ditemukan lewat pengujian manual, diperbaiki, dan diverifikasi ulang.",
    9: "Tekankan verifikasi di perangkat nyata: fingerprint Android, Windows Hello, Cloudflare, dan APK release-signed.",
    10: "Tutup dengan kalimat penutup. Sebutkan pekerjaan yang tersisa.",
    11: "Terima kasih. Buka sesi tanya jawab. Jika ditanya kenapa Avalonia: jawab bahwa tim sudah di .NET, API dan klien berbagi C# dan kontrak, dan fokusnya seimbang antara desktop dan mobile. Flutter/RN lebih kuat di mobile, tetapi Avalonia lebih cocok untuk desktop, Android, dan browser dalam satu codebase. Sebutkan tradeoff ekosistem mobile dan iOS yang belum diuji.",
}


def build():
    if SHOT_SRC.exists():
        Image.open(SHOT_SRC).crop((530, 0, 1180, 960)).save(SHOT)

    prs = Presentation()
    prs.slide_width = Inches(13.333)
    prs.slide_height = Inches(7.5)

    # 1 — Title
    s = new_slide(prs)
    add_text(s, 0.7, 0.82, 7.2, 0.28, "PROYEK AKHIR · REKAYASA PERANGKAT LUNAK · 2026", 10.5, ACCENT, bold=True)
    add_text(s, 0.62, 1.1, 7.2, 1.25, "Omnia", 72, TEXT, bold=True, line_spacing=0.9)
    bar = s.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0.7), Inches(2.55), Inches(0.9), Inches(0.06))
    bar.fill.solid()
    bar.fill.fore_color.rgb = ACCENT
    bar.line.fill.background()
    bar.shadow.inherit = False
    add_text(s, 0.68, 2.82, 7.0, 1.25, "Sinkronkan clipboard\nantar perangkat Anda.", 32, TEXT, bold=True, line_spacing=1.05)
    add_text(s, 0.7, 4.35, 6.6, 0.8,
             "Copy di satu perangkat, tempel di perangkat lain.\nSinkron real-time, tanpa pairing, bisa di-host sendiri.", 13.5, MUTED, line_spacing=1.2)
    add_chip(s, 0.7, 5.45, 1.55, 0.38, "Self-hosted", GREEN, line=RGBColor(0x1F, 0x5A, 0x46))
    add_chip(s, 2.38, 5.45, 1.95, 0.38, "Real-time SignalR", ACCENT, line=RGBColor(0x2A, 0x38, 0x6A))
    add_chip(s, 4.46, 5.45, 1.5, 0.38, "Teks 8 KiB", AMBER, line=RGBColor(0x5C, 0x47, 0x16))
    add_text(s, 0.7, 6.75, 6.5, 0.25, "Omnia v1.0 · 2026", 9.5, DIM)

    add_card(s, 8.25, 1.35, 4.45, 4.95, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 8.55, 1.62, 3.8, 0.25, "SATU AKUN · 4 KLIEN", 9.5, ACCENT, bold=True)
    clients = [("Desktop Avalonia", "Live", GREEN), ("Android Avalonia", "Live", GREEN),
               ("Browser WASM", "Live", GREEN), ("iOS Avalonia", "target", DIM)]
    for i, (name, tag, tag_color) in enumerate(clients):
        y = 2.05 + i * 0.68
        add_card(s, 8.55, y, 3.85, 0.56, fill=SURFACE2, line=BORDER, radius=0.14)
        add_text(s, 8.78, y, 2.6, 0.56, name, 12, TEXT, bold=True, anchor=MSO_ANCHOR.MIDDLE)
        add_text(s, 11.35, y, 0.85, 0.56, tag, 9, tag_color, bold=True,
                 align=PP_ALIGN.RIGHT, anchor=MSO_ANCHOR.MIDDLE)
    add_text(s, 8.55, 4.95, 3.85, 0.6,
             "SignalR mengirim update ke semua koneksi akun.\nSetelah reconnect, klien mengambil ulang daftar klip.", 9.5, MUTED, line_spacing=1.2)

    # 2 — Problem / users
    s = new_slide(prs)
    add_header(s, "01 · Masalah & pengguna", "Memindahkan teks antar perangkat masih merepotkan")
    problems = [
        ("Copy di laptop, butuh di ponsel",
         "Email ke diri sendiri, chat, atau catatan: butuh akun tambahan, langkah manual, dan sering basi."),
        ("Alat sync butuh pairing",
         "Banyak alat hanya jalan di satu OS atau lewat cloud pihak ketiga, dan pairing menambah langkah."),
        ("Self-hoster butuh relay sendiri",
         "Ingin relay di hardware sendiri, dengan akun yang terisolasi."),
    ]
    for i, (title, desc) in enumerate(problems):
        y = 1.7 + i * 1.15
        add_card(s, 0.6, y, 6.4, 1.0, fill=SURFACE, line=BORDER, radius=0.1)
        dot = s.shapes.add_shape(MSO_SHAPE.OVAL, Inches(0.85), Inches(y + 0.24), Inches(0.14), Inches(0.14))
        dot.fill.solid()
        dot.fill.fore_color.rgb = ACCENT
        dot.line.fill.background()
        dot.shadow.inherit = False
        add_text(s, 1.15, y + 0.15, 5.6, 0.3, title, 14, TEXT, bold=True)
        add_text(s, 1.15, y + 0.48, 5.6, 0.45, desc, 11, MUTED, line_spacing=1.05)

    add_card(s, 7.3, 1.7, 5.4, 2.2, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 7.6, 1.9, 4.8, 0.3, "Pengguna sasaran", 14, TEXT, bold=True)
    add_bullets(s, 7.6, 2.32, 4.8, 1.4, [
        "Satu orang dengan dua perangkat atau lebih.",
        "Self-hoster yang ingin relay di hardware sendiri.",
        "Tim kecil/keluarga dengan akun terisolasi.",
    ], size=11, space_after=6)

    add_card(s, 7.3, 4.15, 5.4, 1.55, fill=ACCENT_DARK, line=ACCENT, radius=0.1)
    add_text(s, 7.6, 4.32, 4.8, 0.35, "Omnia", 18, ACCENT, bold=True)
    add_text(s, 7.6, 4.75, 4.8, 0.8,
             "Akun jadi kanal sinkronisasi: tanpa pairing, real-time, dan bisa di-host sendiri.",
             12.5, TEXT, line_spacing=1.15)
    add_text(s, 0.62, 5.85, 6.4, 0.5,
             "Fokus: teks pendek seperti URL, alamat, dan potongan kode.", 11, MUTED)

    # 3 — Features
    s = new_slide(prs)
    add_header(s, "02 · Fitur", "Fitur: selesai vs target awal",
               "MVP teks yang andal. Batasan di bawah ini sengaja di luar lingkup v1.0.")
    add_text(s, 0.8, 1.85, 5.0, 0.22, "TARGET MVP", 8.5, DIM, bold=True)
    add_text(s, 6.1, 1.85, 3.0, 0.22, "STATUS", 8.5, DIM, bold=True)
    rows = [
        ("Akun email/password, JWT + refresh berputar", "Selesai", GREEN, 0.52),
        ("Daftar klip real-time antar perangkat (SignalR)", "Selesai", GREEN, 0.52),
        ("Buat, copy, hapus klip; validasi input kosong", "Selesai", GREEN, 0.52),
        ("Sinkronisasi clipboard OS dua arah", "Desktop penuh · Android best-effort · iOS/Browser manual", AMBER, 0.64),
        ("Vault lock (Windows Hello / fingerprint)", "Selesai dan terverifikasi", GREEN, 0.52),
        ("Toggle pause yang tersimpan", "Selesai", GREEN, 0.52),
        ("Cache baca terenkripsi + cold start offline", "Selesai", GREEN, 0.52),
        ("Self-hosted: PostgreSQL, migrasi, health check", "Selesai", GREEN, 0.52),
    ]
    y = 2.15
    for i, (target, status, color, height) in enumerate(rows):
        add_card(s, 0.6, y, 8.7, height, fill=SURFACE if i % 2 == 0 else SURFACE3,
                 line=BORDER, radius=0.12, line_width=0.5)
        add_text(s, 0.82, y, 5.2, height, target, 11, TEXT, anchor=MSO_ANCHOR.MIDDLE)
        add_text(s, 6.1, y, 3.0, height, status, 10 if i == 3 else 10.5, color, bold=i != 3,
                 anchor=MSO_ANCHOR.MIDDLE, line_spacing=1.0)
        y += height + 0.05

    add_card(s, 9.55, 1.85, 3.2, 4.25, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 9.82, 2.05, 2.7, 0.3, "Di luar lingkup v1.0", 13, TEXT, bold=True)
    add_bullets(s, 9.82, 2.48, 2.7, 2.8, [
        "file, gambar, rich text",
        "enkripsi end-to-end",
        "tulis offline",
        "multi-instance",
        "reset password",
        "distribusi store",
    ], size=10.5, space_after=5)
    add_text(s, 9.82, 5.5, 2.7, 0.45, "Klip teks murni,\nmaks 8 KiB.", 10, ACCENT, bold=True, line_spacing=1.1)

    # 4 — Architecture (all clients on the left)
    s = new_slide(prs)
    add_header(s, "03 · Arsitektur", "Arsitektur aplikasi",
               "Semua klien ada di kiri. Satu origin HTTPS lewat tunnel, dan server tetap otoritatif.")
    add_text(s, 0.62, 1.9, 2.3, 0.22, "CLIENTS", 9, ACCENT, bold=True)
    client_names = ["Desktop Avalonia", "Android Avalonia", "iOS Avalonia", "Browser WASM"]
    client_ys = [2.2, 2.95, 3.7, 4.45]
    for name, cy in zip(client_names, client_ys):
        add_box(s, 0.6, cy, 2.4, 0.62, name, title_size=11)
    # bus from clients to tunnel
    for cy in client_ys:
        add_line(s, 3.0, cy + 0.31, 3.25, cy + 0.31, color=BORDER, width=1.5)
    add_line(s, 3.25, client_ys[0] + 0.31, 3.25, client_ys[-1] + 0.31, color=BORDER, width=1.5)
    add_arrow(s, 3.25, 3.325, 3.8, 3.325, color=ACCENT, width=1.75)
    add_box(s, 3.8, 2.95, 1.75, 0.75, "nginx / tunnel", sub="HTTPS · same-origin")
    add_arrow(s, 5.55, 3.325, 6.0, 3.325, color=ACCENT, width=1.75)
    add_box(s, 6.0, 2.95, 1.95, 0.75, "ASP.NET Core API", sub="auth · clips · hub")
    # API -> PG / SignalR bus
    add_line(s, 7.95, 3.325, 8.2, 3.325, color=BORDER, width=1.5)
    add_line(s, 8.2, 2.475, 8.2, 4.125, color=BORDER, width=1.5)
    add_arrow(s, 8.2, 2.475, 8.5, 2.475, color=ACCENT, width=1.5)
    add_arrow(s, 8.2, 4.125, 8.5, 4.125, color=ACCENT, width=1.5)
    add_box(s, 8.5, 2.1, 1.9, 0.75, "PostgreSQL 17", sub="user · token · klip")
    add_box(s, 8.5, 3.75, 1.9, 0.75, "SignalR hub", sub="broadcast realtime")
    # realtime push: hub -> tunnel -> clients
    add_line(s, 9.45, 4.5, 9.45, 5.0, color=CYAN, width=1.25, dashed=True)
    add_line(s, 9.45, 5.0, 4.675, 5.0, color=CYAN, width=1.25, dashed=True)
    add_arrow(s, 4.675, 5.0, 4.675, 3.7, color=CYAN, width=1.25, dashed=True)
    add_text(s, 6.2, 4.72, 2.2, 0.22, "push realtime", 8.5, CYAN, align=PP_ALIGN.CENTER)

    add_card(s, 10.7, 2.1, 2.05, 3.15, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 10.9, 2.26, 1.7, 0.22, "ALUR", 8.5, ACCENT, bold=True)
    add_bullets(s, 10.9, 2.55, 1.75, 2.5, [
        "Klien → tunnel: HTTPS",
        "API → PostgreSQL: data",
        "API → SignalR → tunnel → klien: update real-time",
        "Reconnect: ambil ulang halaman",
    ], size=8.2, space_after=5, bullet_color=CYAN)

    add_bullets(s, 0.62, 5.42, 5.9, 1.35, [
        "Klien Avalonia (Desktop, Android, Browser) memakai satu pustaka UI/MVVM bersama.",
        "API ASP.NET Core menangani auth JWT, CRUD klip, dan hub SignalR.",
        "PostgreSQL 17 menyimpan user, refresh token, dan klip; migrasi dijalankan job terpisah.",
    ], size=10.5, space_after=4)
    add_bullets(s, 6.8, 5.42, 5.9, 1.35, [
        "nginx menyajikan klien browser dan mem-proxy /auth, /clips, /hubs pada origin yang sama.",
        "SignalR mengirim klip baru atau penghapusan ke semua koneksi akun; reconnect mengambil ulang halaman.",
        "Klien menyimpan sesi dan cache baca terenkripsi; server tetap otoritatif.",
    ], size=10.5, space_after=4)

    # 5 — Demo
    s = new_slide(prs)
    add_header(s, "04 · Demo langsung", "Satu akun di tiga klien",
               "Cloudflare quick tunnel: HTTPS tanpa interstitial.")
    add_card(s, 0.6, 1.85, 7.7, 0.78, fill=SURFACE2, line=ACCENT, radius=0.12, line_width=1.0)
    add_text(s, 0.8, 1.93, 2.5, 0.2, "URL DEMO", 8.5, DIM, bold=True)
    add_text(s, 0.8, 2.12, 6.5, 0.4, "https://lead-combines-sees-criterion.trycloudflare.com", 14.5, TEXT, bold=True, font=MONO)
    add_chip(s, 7.55, 2.07, 0.58, 0.3, "LIVE", GREEN, line=RGBColor(0x1F, 0x5A, 0x46), fill=RGBColor(0x0E, 0x2A, 0x22))
    add_text(s, 0.62, 2.75, 7.7, 0.28,
             "Akun demo: cf-e2e-1797516703@example.com  ·  correct-horse-battery-staple", 10, MUTED, font=MONO)
    steps = [
        [("Masuk", True, TEXT), (" di Android (emulator atau HP), lalu workspace muncul dengan status ", False, TEXT), ("Live", True, GREEN), (".", False, TEXT)],
        [("Kirim klip", True, TEXT), (" dari Android; klip muncul di Desktop dan browser tanpa refresh.", False, TEXT)],
        [("Tap klip", True, TEXT), (" di Android untuk menyalin, lalu tempel di aplikasi lain.", False, TEXT)],
        [("Swipe kiri", True, TEXT), (" klip untuk menghapusnya di semua klien.", False, TEXT)],
        [("Account → Back to clips", True, TEXT), (" untuk kembali ke workspace tanpa logout.", False, TEXT)],
        [("Kirim input kosong", True, TEXT), ("; validasi muncul inline dan tidak ada klip baru.", False, TEXT)],
    ]
    for i, runs in enumerate(steps):
        add_numbered_step(s, 0.66, 3.18 + i * 0.48, i + 1, runs, size=11.2)
    add_text(s, 0.62, 6.12, 7.7, 0.25,
             "Vault lock sudah diuji: fingerprint di Android dan Windows Hello di Desktop, termasuk lock, unlock, dan auto-lock.",
             9.8, GREEN)
    add_text(s, 0.62, 6.42, 7.7, 0.4,
             "Kalau tunnel mati: adb reverse tcp:8080 tcp:8080 + API lokal + APK default, atau tampilkan rekaman/screenshot.",
             9.2, DIM, line_spacing=1.1)
    add_card(s, 8.7, 1.85, 4.05, 4.95, fill=SURFACE3, line=BORDER, radius=0.1)
    if SHOT.exists():
        s.shapes.add_picture(str(SHOT), Inches(9.2), Inches(1.98), width=Inches(3.05), height=Inches(4.5))
    add_text(s, 8.85, 6.55, 3.75, 0.22, "Web: Live, sinkron real-time", 8.8, MUTED, align=PP_ALIGN.CENTER)

    # 6 — Failure handling
    s = new_slide(prs)
    add_header(s, "05 · Ketahanan", "Respons terhadap kegagalan",
               "Setiap kegagalan punya pesan dan langkah pulih.")
    failures = [
        ("Input kosong", "Tombol Send tidak membuat klip. Muncul \"Type a clip before sending.\" di klien dan validasi server.", AMBER),
        ("Server tidak terjangkau", "Notifikasi \"Could not reach the server\" dengan Try again; form tetap bisa dipakai.", RED),
        ("Sesi kedaluwarsa", "Kembali ke login dengan pesan \"Session expired\".", AMBER),
        ("Hub putus", "Status Reconnecting; setelah pulih, daftar diambil ulang.", CYAN),
        ("Cache rusak / terpotong", "Cache dihapus dan diabaikan; aplikasi tetap jalan.", GREEN),
    ]
    for i, (title, desc, color) in enumerate(failures):
        col = i % 3
        row = i // 3
        x = 0.6 + col * 4.09
        y = 1.85 + row * 2.3
        add_card(s, x, y, 3.95, 2.15, fill=SURFACE, line=BORDER, radius=0.1)
        dot = s.shapes.add_shape(MSO_SHAPE.OVAL, Inches(x + 0.25), Inches(y + 0.28), Inches(0.12), Inches(0.12))
        dot.fill.solid()
        dot.fill.fore_color.rgb = color
        dot.line.fill.background()
        dot.shadow.inherit = False
        add_text(s, x + 0.46, y + 0.2, 3.25, 0.32, title, 13, TEXT, bold=True)
        add_text(s, x + 0.25, y + 0.66, 3.45, 1.3, desc, 10.5, MUTED, line_spacing=1.15)
    x, y = 0.6 + 2 * 4.09, 1.85 + 2.3
    add_card(s, x, y, 3.95, 2.15, fill=ACCENT_DARK, line=ACCENT, radius=0.1)
    add_text(s, x + 0.25, y + 0.2, 3.45, 0.32, "Prinsip", 13, ACCENT, bold=True)
    add_text(s, x + 0.25, y + 0.66, 3.45, 1.3,
             "Server tetap otoritatif. Klien menampilkan error dan menyediakan Try again atau reconnect.", 12, TEXT, line_spacing=1.15)

    # 7 — Testing
    s = new_slide(prs)
    add_header(s, "06 · Pengujian", "Pengujian",
               "Unit, integrasi, E2E UI, dan E2E lintas perangkat.")
    stats = [("257", "Unit test klien", ACCENT), ("109", "Unit/integration API", ACCENT),
             ("366", "Total unit test", GREEN), ("8", "Desktop UI E2E", ACCENT)]
    for i, (value, label, color) in enumerate(stats):
        x = 0.6 + i * 3.09
        add_card(s, x, 1.85, 2.9, 1.15, fill=SURFACE, line=BORDER, radius=0.1)
        add_text(s, x + 0.22, 1.98, 2.4, 0.55, value, 28, color, bold=True)
        add_text(s, x + 0.22, 2.55, 2.4, 0.25, label, 9.5, MUTED)
    add_text(s, 0.62, 3.3, 7.5, 0.25, "E2E & VERIFIKASI", 9, ACCENT, bold=True)
    add_bullets(s, 0.62, 3.65, 7.5, 2.5, [
        "Cloudflare E2E (web, Android, desktop): sign-in, sync real-time, validasi input; PASS.",
        "Fingerprint Android dan Windows Hello: lock, unlock, auto-lock; PASS.",
        "Android smoke E2E: emulator, release-signed tunnel APK; PASS.",
        "Sinkronisasi Desktop ↔ Android: manual PASS dua arah.",
        "CI: build, unit, API Testcontainers, Docker context, desktop E2E; workflow Android manual.",
    ], size=10.8, space_after=5)
    add_text(s, 0.62, 6.28, 7.5, 0.35,
             "Unit test fokus aturan bisnis: auth, user scoping, duplikat berurutan, debounce/coalesce, echo suppression, pause, cache, reconnect.",
             8.8, DIM, line_spacing=1.1)
    add_card(s, 8.4, 3.3, 4.35, 3.0, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 8.65, 3.48, 3.9, 0.3, "Dua isu dari E2E", 12.5, TEXT, bold=True)
    for i, (title, desc, color) in enumerate([
        ("Token store basi (DPAPI)", "Dipulihkan; 3 tes baru untuk file rusak atau kunci salah panjang.", AMBER),
        ("CSP importmap", "Hash disinkronkan dan script refresh ditambahkan; web bisa boot lagi.", CYAN),
    ]):
        yy = 3.92 + i * 0.95
        badge = s.shapes.add_shape(MSO_SHAPE.OVAL, Inches(8.65), Inches(yy), Inches(0.26), Inches(0.26))
        badge.fill.solid()
        badge.fill.fore_color.rgb = color
        badge.line.fill.background()
        badge.shadow.inherit = False
        add_text(s, 8.65, yy, 0.26, 0.26, str(i + 1), 9, BG, bold=True, align=PP_ALIGN.CENTER, anchor=MSO_ANCHOR.MIDDLE)
        add_text(s, 9.02, yy - 0.03, 3.5, 0.25, title, 10.5, TEXT, bold=True)
        add_text(s, 9.02, yy + 0.24, 3.5, 0.5, desc, 9.3, MUTED, line_spacing=1.1)
    add_text(s, 8.65, 5.9, 3.9, 0.25, "Keduanya sudah diperbaiki dan diuji.", 9.3, GREEN, bold=True)

    # 8 — UAT
    s = new_slide(prs)
    add_header(s, "07 · UAT", "Temuan penting: clipboard Desktop",
               "Pengujian manual menemukan bug ini, lalu kami perbaiki dan verifikasi ulang.")
    uat = [
        ("1 · Temuan", "Klip dari perangkat lain muncul di daftar, tetapi tidak masuk ke clipboard OS.", AMBER),
        ("2 · Akar masalah", "Penulisan clipboard berjalan di thread callback SignalR; Avalonia hanya boleh di UI thread; exception ditelan.", RED),
        ("3 · Perbaikan", "AvaloniaClipboardService memarshal baca/tulis ke Dispatcher.UIThread; fast path saat window belum terpasang.", ACCENT),
        ("4 · Verifikasi", "Set-Clipboard → klip di server; POST /clips → teks muncul di clipboard OS. Dua arah diuji langsung.", GREEN),
    ]
    for i, (kicker, body, color) in enumerate(uat):
        x = 0.6 + i * 3.12
        add_card(s, x, 1.95, 2.8, 2.35, fill=SURFACE, line=BORDER, radius=0.1)
        add_text(s, x + 0.22, 2.12, 2.4, 0.22, kicker, 9, color, bold=True)
        add_text(s, x + 0.22, 2.45, 2.4, 1.7, body, 10.2, MUTED, line_spacing=1.15)
        if i < 3:
            add_arrow(s, x + 2.85, 3.12, x + 3.08, 3.12, color=ACCENT, width=1.5)
    add_card(s, 0.6, 4.7, 5.9, 1.7, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 0.85, 4.88, 5.4, 0.25, "Keterbatasan", 12.5, AMBER, bold=True)
    add_bullets(s, 0.85, 5.22, 5.4, 1.05, [
        "UAT masih internal; belum ada pengguna eksternal.",
        "Temuan seperti ini bisa lolos dari unit test karena fake clipboard.",
    ], size=10.2, space_after=3)
    add_card(s, 6.8, 4.7, 5.9, 1.7, fill=ACCENT_DARK, line=ACCENT, radius=0.1)
    add_text(s, 7.05, 4.88, 5.4, 0.25, "Pelajaran", 12.5, ACCENT, bold=True)
    add_bullets(s, 7.05, 5.22, 5.4, 1.05, [
        "Pisahkan lapisan UI/OS dari logika; uji clipboard dengan OS nyata.",
        "Masukkan pengujian OS nyata ke checklist rilis.",
    ], size=10.2, space_after=3)

    # 9 — Security
    s = new_slide(prs)
    add_header(s, "08 · Keamanan", "Keamanan & hardening",
               "Kami verifikasi di build tunnel dan perangkat nyata.")
    sec = [
        ("Vault lock",
         "Fingerprint Android dan Windows Hello; Lock now; auto-lock saat app ke background atau window deactivated; layar terkunci tanpa fallback.",
         "Terverifikasi: lock, unlock, auto-lock, restart.", GREEN),
        ("Token & cache",
         "DPAPI / AES-GCM; token store pulih dari file basi atau rusak; cache baca terenkripsi; server tetap otoritatif.",
         "Terverifikasi: corrupt token/key test (257 client tests).", GREEN),
        ("Web",
         "CSP + HSTS; importmap diizinkan lewat SHA-256; script refresh hash; nginx same-origin proxy.",
         "Terverifikasi: login dan workspace via Cloudflare.", GREEN),
        ("APK & supply chain",
         "Release-signed v1+v2+v3; APK submission terpisah dari tunnel APK; SBOM + Trivy di CI; OWASP/threat model docs.",
         "Terverifikasi: APK release-signed, SBOM + Trivy di CI.", GREEN),
    ]
    for i, (title, body, note, color) in enumerate(sec):
        col = i % 2
        row = i // 2
        x = 0.6 + col * 6.2
        y = 1.85 + row * 2.2
        add_card(s, x, y, 5.9, 2.0, fill=SURFACE, line=BORDER, radius=0.1)
        add_text(s, x + 0.25, y + 0.18, 5.4, 0.3, title, 13.5, TEXT, bold=True)
        add_text(s, x + 0.25, y + 0.56, 5.4, 0.9, body, 10.3, MUTED, line_spacing=1.12)
        add_text(s, x + 0.25, y + 1.55, 5.4, 0.25, note, 9.2, color, bold=True)
    add_text(s, 0.62, 6.35, 12.1, 0.35,
             "Risiko tersisa: TLS quick tunnel berakhir di edge Cloudflare. Untuk produksi, pakai named tunnel dengan access control atau TLS self-hosted.",
             9.2, DIM)

    # 10 — Status
    s = new_slide(prs)
    add_header(s, "09 · Status", "Status & langkah berikutnya")
    columns = [
        ("Selesai", GREEN, [
            "MVP teks & real-time sync.",
            "Clipboard Desktop/Android; cache offline.",
            "Deployment privat + Cloudflare HTTPS.",
            "APK release-signed; vault lock fingerprint/Windows Hello.",
            "E2E tiga klien.",
        ]),
        ("Terbuka", AMBER, [
            "Rekaman demo.mp4.",
            "UAT pengguna eksternal.",
            "File/gambar/rich text (di luar lingkup).",
            "Enkripsi end-to-end.",
        ]),
        ("Pelajaran", ACCENT, [
            "Pisahkan UI/OS dari logika.",
            "Uji clipboard dengan OS nyata.",
            "Server tetap otoritatif.",
            "E2E menemukan bug yang unit test lewatkan.",
        ]),
    ]
    for i, (title, color, items) in enumerate(columns):
        x = 0.6 + i * 4.12
        add_card(s, x, 1.85, 3.9, 3.9, fill=SURFACE, line=BORDER, radius=0.1)
        add_text(s, x + 0.25, 2.02, 3.4, 0.3, title, 14, color, bold=True)
        add_bullets(s, x + 0.25, 2.45, 3.4, 3.1, items, size=10.8, space_after=6)
    add_card(s, 0.6, 6.0, 12.13, 0.8, fill=ACCENT_DARK, line=ACCENT, radius=0.1)
    add_text(s, 0.9, 6.12, 11.5, 0.55,
             "Omnia memindahkan teks antar perangkat Anda tanpa pairing, dalam hitungan detik, dan bisa Anda host sendiri.",
             13, TEXT, line_spacing=1.1)

    # 11 — Closing
    s = new_slide(prs)
    add_text(s, 0.7, 1.15, 7.2, 0.28, "TERIMA KASIH · Q&A", 10.5, ACCENT, bold=True)
    add_text(s, 0.62, 1.5, 7.2, 1.2, "Omnia", 64, TEXT, bold=True, line_spacing=0.9)
    bar = s.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0.7), Inches(2.75), Inches(0.9), Inches(0.06))
    bar.fill.solid()
    bar.fill.fore_color.rgb = ACCENT
    bar.line.fill.background()
    bar.shadow.inherit = False
    add_text(s, 0.68, 3.02, 7.0, 1.1, "Sinkronkan clipboard\nantar perangkat Anda.", 26, MUTED, line_spacing=1.1)
    add_text(s, 0.7, 4.55, 11.5, 0.3, "Demo: https://lead-combines-sees-criterion.trycloudflare.com", 12, ACCENT, font=MONO)
    add_text(s, 0.7, 6.35, 8, 0.25, "Presentasi Proyek Akhir · Rekayasa Perangkat Lunak · 2026", 9.5, DIM)
    add_card(s, 8.55, 1.5, 4.1, 3.6, fill=SURFACE, line=BORDER, radius=0.1)
    add_text(s, 8.85, 1.75, 3.5, 0.25, "LIVE DEMO", 9, ACCENT, bold=True)
    add_text(s, 8.85, 2.15, 3.5, 0.35, "3 klien · 1 akun", 18, TEXT, bold=True)
    add_text(s, 8.85, 2.7, 3.5, 1.8,
             "Web, Android, dan Desktop tersinkron lewat Cloudflare HTTPS.\n\nVault lock: fingerprint dan Windows Hello.",
             11, MUTED, line_spacing=1.25)
    add_chip(s, 8.85, 4.45, 0.9, 0.32, "LIVE", GREEN, line=RGBColor(0x1F, 0x5A, 0x46), fill=RGBColor(0x0E, 0x2A, 0x22))

    for idx, slide in enumerate(prs.slides, start=1):
        if idx not in (1, 11):
            add_footer(slide, idx)
        if idx in NOTES:
            slide.notes_slide.notes_text_frame.text = NOTES[idx]

    prs.save(OUT)
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    build()
