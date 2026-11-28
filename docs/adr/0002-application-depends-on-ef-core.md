# ADR-0002: طبقة Application تعتمد على EF Core بدون Repositories

- الحالة: معتمد
- التاريخ: 2026-11-28

## القرار

الخدمات في Application تستعلم عبر واجهة `IAppDbContext`، ولا نكتب Repositories.

## السبب

`DbSet` و`DbContext` يوفران وظيفة Repository و Unit of Work، فأي طبقة فوقهما تكرار.

## النتيجة

- Application تعتمد على حزمة `Microsoft.EntityFrameworkCore` فقط، بدون أي كود خاص بمزوّد SQL.
- الكود الخاص بالمزوّد يبقى في Infrastructure.
- القاعدة تُفرض باختبار معماري.
