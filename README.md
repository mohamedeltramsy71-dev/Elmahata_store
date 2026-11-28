# Elmahata Store

نظام لمحل إكسسوارات الموبايلات: برنامج كاشير (WPF) على كمبيوتر المحل، وموقع (Angular)،
بباك إند واحد (ASP.NET Core 8, Clean Architecture) وقاعدة بيانات SQL Server واحدة.

## المتطلبات

| الأداة | النسخة |
|---|---|
| .NET SDK | 8.0.421 (مثبّتة في `global.json`) |
| SQL Server | Express |
| Git | أي نسخة حديثة |

## البدء

```powershell
git clone https://github.com/mohamedeltramsy71-dev/Elmahata_store.git
cd Elmahata_store
dotnet --version
dotnet tool restore
```

البناء والاختبار:

```powershell
cd backend
dotnet build
dotnet test
```

## هيكل المستودع

| المسار | المحتوى |
|---|---|
| `backend/` | الحل والمشاريع والاختبارات |
| `desktop/` | برنامج الكاشير WPF (لاحقاً) |
| `frontend/` | موقع Angular (لاحقاً) |
| `docs/` | الخطط والـ ERD والقرارات المعمارية وملفات النشر |

## التوثيق

- [خطة المجموعة 1](docs/plans/PLAN-01-Foundation.md)
- [ERD المجموعة 1](docs/erd/ERD-01-Foundation.md)
- [وثيقة المتطلبات v4](docs/v4.pdf)

## قواعد العمل

- لا أسرار في الكود: `dotnet user-secrets` محلياً ومتغيرات البيئة في الإنتاج.
- commit مستقل لكل خطوة بعد بناء نظيف واختبارات ناجحة.
- Pull Request لكل مرحلة إلى `main`.
