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

الإعدادات السرية محلياً بـ `dotnet user-secrets` (من مجلد `backend\src\Elmahata.API`): `ConnectionStrings:Default` و`Jwt:SigningKey` و`Seed:Owner:FullName` و`Seed:Owner:UserName` و`Seed:Owner:Password`. قائمة كل الإعدادات في [ENV.md](docs/deploy/ENV.md).

## هيكل المستودع

| المسار | المحتوى |
|---|---|
| `backend/` | الحل والمشاريع والاختبارات |
| `desktop/` | برنامج الكاشير WPF (لاحقاً) |
| `frontend/` | موقع Angular (لاحقاً) |
| `docs/` | الخطط والـ ERD وحالة المشروع وملفات النشر |

## التوثيق

- [حالة المشروع](docs/PROJECT-STATE.md)
- [هيكل المشروع وأماكن الملفات](docs/PROJECT-STRUCTURE.md)
- [خطة المجموعة 1](docs/plans/PLAN-01-Foundation.md)
- [ERD المجموعة 1](docs/erd/ERD-01-Foundation.md)
- [وثيقة المتطلبات v4](docs/v4.pdf)
- [متغيرات البيئة](docs/deploy/ENV.md) و[دليل النشر والتشغيل](docs/deploy/RUNBOOK.md)

## قواعد العمل

- لا أسرار في الكود: `dotnet user-secrets` محلياً ومتغيرات البيئة في الإنتاج.
- commit مستقل لكل خطوة بعد بناء نظيف واختبارات ناجحة.
- Pull Request لكل مرحلة إلى `main`.
