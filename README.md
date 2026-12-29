# Venezia ERP — سيراميكا فينيسيا

ريبو موحّد يضم كود برنامج فينيسيا بالكامل.

## الهيكل / Structure

- **`python/`** — برنامج الديسكتوب (PySide6) + الويب (Flask).
  ده **المصدر الأساسي** (source of truth) — أي منطق أو معادلات أو شاشات تُنقل منه.
- **`csharp/`** — النسخة الجديدة بلغة C#/.NET (Avalonia)، تطابق البايثون.

## ملاحظات
- النسختان (بايثون + C#) والويب لازم يفضلوا متطابقين: أي تعديل في واحد يتعمل في التلاتة.
- ملفات البناء (GitHub Actions) محفوظة داخل `python/.github/` و `csharp/.github/`
  وهتتفعّل عند إعداد البناء الموحّد لاحقًا.

---

Unified repository for the Ceramica Venezia ERP.

- `python/` — desktop (PySide6) + web (Flask), the source of truth.
- `csharp/` — C#/.NET (Avalonia) rewrite, matching the Python program.
