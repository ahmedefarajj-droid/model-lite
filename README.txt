Model Lite - Revit 2022 / 2023 / 2024 / 2025 / 2026
Created by Ahmed Abdelmoniem and Ahmed Elsayed

التسطيب: دبل كليك على Setup.bat. افتح Revit بعدها، هتلاقي تاب Model Lite.
التحديث: زرار Update في التاب.
الإزالة: اقفل Revit ودبل كليك على Uninstall.bat.

حط الماوس على أي زرار في Revit هيظهرلك شرح وفيديو قصير.

قبل الفتح:
- Links Report    : كل اللينكات من غير ما تفتح الموديل - النسخة، الحجم، المفقود، المتكرر.
- Unload Links    : غير الـ workshared: نسخة _Lite.rvt من غير اللينكات اللي تختارها، والأصلي ما بيتلمسش.
                    الـ workshared: اللينكات اللي تشيلها بتتعمل Unload for me في الـ local بتاعك بس. التيم والـ central مش بيتأثروا.
- Light Open      : يفتح الـ workshared بالـ worksets اللي محتاجها بس، وبيفتح الـ local بتاعك بدل ما ينسخ الـ central.
- Reopen Last     : آخر موديل بنفس الـ worksets بدوسة واحدة.

وانت شغال:
- Workset Explorer: كل workset فيه إيه. بيتحفظ عندك عشان Light Open يعرضه قبل الفتح.
- Workset Check   : كل لينك على workset لوحده ولا لأ.
- Open View Lite  : يفتح view واللينكات اللي تختارها مخفية مؤقتًا قبل الرسم.
- 3D Box          : 3D لمنطقة البلان (الدور ده للي فوقه) أو حوالين العناصر المحددة.
- Lite View       : يخفي اللينكات مؤقتًا في الـ view الحالية، ودوسة تانية ترجّعها.
- Links Panel     : Unload for me / Reload. التيم مش بيتأثر.

Families:
- Family CAD Finder : الـ families اللي جواها CAD من الأتقل للأخف. تعلّم وتدوس Remove CAD: backup لكل family بالـ CAD، وبعدين يمسح الـ CAD ويعمل Load للنسخة الخفيفة. ده بيعدّل الموديل.
- Restore Family CAD: يرجّع الـ families بالـ CAD من الـ backup.

مفيش حاجة بتعمل Sync لوحدها.
