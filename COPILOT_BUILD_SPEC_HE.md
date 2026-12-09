# DOMINO RUSH — מפרט־על לבנייה ב‑VS Code Copilot

> סטטוס: מסמך תכנון מחייב לאבטיפוס, לא מסמך איזון סופי.  
> שפת המסמך: עברית. שמות הפעולות ומונחי המשחק בקוד ובממשק: אנגלית.  
> עיקרון עליון: סביבת פיתוח מבודדת, ללא אינטרנט וללא הורדה אוטומטית של חבילות, נכסים, פונטים, שירותים או קוד.

---

## 0. הוראה ישירה ל‑Copilot

קרא את כל המסמך לפני כתיבת קוד. בנה את המערכת בשלבים המוגדרים כאן, החל ב‑Phase 0 ולאחריו Vertical Slice של Phase 1. אין לדלג על שערי האישור, אין להוסיף חבילת NuGet/npm/CDN, אין ליצור תלות בשירות חיצוני, ואין להחליף החלטת משחק בהחלטה אחרת בלי לתעד ADR ולבקש הכרעה.

בכל שלב:

1. כתוב קוד קטן, דטרמיניסטי וניתן לבדיקה.
2. הרץ את הבדיקות הקיימות לפני ואחרי שינוי.
3. אל תבצע קריאת רשת בזמן build, test או runtime.
4. אם חסר רכיב שאינו קיים כבר בסביבה המאושרת — עצור, הוסף אותו ל־`LICENSE_AND_APPROVALS.md` במצב `PENDING`, והמשך בפתרון ללא תלות או ב־stub פנימי בלבד.
5. לעולם אל תעניק פרס פעמיים עקב retry, רענון עמוד, לחיצה כפולה או כשל באמצע כתיבה.
6. כל תוצאה אקראית נקבעת לפני האנימציה ונשמרת; האנימציה מציגה תוצאה ואינה קובעת אותה.
7. אבן `Mystery` יכולה להועיל בלבד. אין לה תוצאה שלילית, איבוד פרס, הורדת מכפיל או פגיעה בהתקדמות.

---

# 1. חזון המוצר

## 1.1 שם עבודה

**DOMINO RUSH**. זהו שם זמני בלבד. אין להשקיע עדיין בדומיין, סימן מסחר או מיתוג סופי.

## 1.2 משפט המוצר

משחק מזל קליל ביד אחת שבו השחקן בונה בלחיצה רצף אבני דומינו אקראיות עם כוחות, מחליט מתי להפיל אותו, וצופה בתגובת שרשרת שמממשת שילובים, פרסים והתקדמות לרצף הבא.

## 1.3 הבידול המרכזי

לא רק “אבנים נופלות”. יש שני רגעי מתח נפרדים:

1. **BUILD / PLACE** — מהי האבן הבאה, ומהו הפוטנציאל שהרצף בונה?
2. **TOPPLE** — אילו אירועים חיוביים ייחשפו, כיצד הכוחות יפעילו זה את זה, ומה ימומש ויישמר לרצף הבא?

ההיסטוריה כן משפיעה: הרצף עצמו מתאפס לאחר `TOPPLE`, אך פריטי `Legacy`, התקדמות, שדרוגים ומכפילים מוגבלים יכולים להשפיע על הרצף הבא.

## 1.4 עקרונות חוויית משתמש

- שתי פעולות מרכזיות בלבד: `PLACE` ו־`TOPPLE`.
- פשוט להבנה ללא מדריך ארוך; עומק נוצר מהאבנים ומהאינטראקציות.
- כל `TOPPLE` תקין נותן התקדמות מוחשית.
- אין ענישה אקראית, במיוחד לא מ־`Mystery`.
- השחקן רואה את רוב האבנים ואת השילובים שכבר בנה.
- ההפתעה בזמן ההפלה היא חיובית ומוגבלת, לא אובדן של דבר שהוצג כמובטח.
- `Normal`, `Fast` ו־`Skip` נותנים בדיוק אותה תוצאת משחק.
- יעד לאבטיפוס: הפעולה הבסיסית נשארת מספקת גם לאחר 100 מחזורים, לפני קווסטים, חנות, קבוצות או עונות.

## 1.5 מחוץ להיקף האבטיפוס

לא לבנות כעת:

- רכישות בכסף, פרסומות, הימורים או loot boxes בתשלום.
- קבוצות, צ'אט, PvP, עונות או אירועים חיים.
- משחק צדדי מבוסס מיומנות.
- `SPLITTER` ומסלולי דומינו מתפצלים.
- דומיין ציבורי, ענן ציבורי או שירות SaaS.
- נכסים גרפיים/מוזיקליים שהורדו מבחוץ.

המערכת תכין נקודות הרחבה עבור אלה, אבל לא תממש אותם לפני שהליבה הוכחה.

---

# 2. החלטות משחק מחייבות

## 2.1 מחזור קצר

`PLACE → PLACE → ... → TOPPLE → REWARDS → RESET SEQUENCE`

### PLACE

- עולה תור אחד.
- מוסיף אבן אחת לסוף הרצף.
- סוג האבן ותכונותיה הקבועות נקבעים בעת ההנחה.
- האבן מוצגת מיד. אם זו `Mystery`, סוג האבן גלוי אך הפרס החיובי המדויק נשאר נסתר.
- הרצף והשילובים הפוטנציאליים נשמרים מיידית.
- אם אין תורות, הפעולה נדחית ללא שינוי מצב.

### TOPPLE

- חינם ואינו צורך תור.
- מקפיא snapshot של הרצף, תצורה, `Legacy Loadout` ומצב ההתקדמות.
- קובע מראש את כל התוצאות האקראיות החיוביות.
- מחשב שילובים, תגובות שרשרת, פרסים, `Topple Charge`, `Legacy` והתקדמות יעד.
- שומר את התוצאה ואת timeline האנימציה באותה יחידת עבודה אטומית.
- רק לאחר שמירה מוצלחת מחזיר ללקוח תוצאת `TOPPLE`.
- מעניק את הפרסים פעם אחת בלבד.
- מאפס את הרצף הפעיל רק לאחר שהפרסים נרשמו.

## 2.2 מחזור ארוך

`Topple → collect Legacy / Charge → upgrade capacity and abilities → unlock stones → build stronger sequences`

מערכות ההתקדמות:

1. **Turn Capacity** — קיבולת התורות עולה בשדרוגים.
2. **Stone Unlocks** — פתיחת סוגי אבנים בהדרגה.
3. **Legacy Collection** — איסוף השפעות חיוביות מהפלות קודמות.
4. **Topple Charge** — מטבע התקדמות שמתקבל רק ממימוש הפלה תקינה.
5. **Perfect Topple** — יעד חיובי משתנה שמתרענן לאחר מימוש.
6. **Topple Multiplier** — בונוס מוגבל לרצפים מוצלחים רבים, עם תקרה ברורה.

## 2.3 מערכת התורות

ערכי ברירת מחדל לאבטיפוס, כולם בקובץ תצורה ולא hard-coded:

| מאפיין | ברירת מחדל |
|---|---:|
| התחדשות | תור אחד כל 180 שניות |
| קיבולת התחלתית | 30 |
| עלות PLACE | 1 |
| עלות TOPPLE | 0 |
| קיבולת מקסימלית באבטיפוס | 100 |

חישוב התחדשות:

```text
elapsed = serverNow - lastRegenerationAt
newTurns = floor(elapsed / regenerationInterval)
currentTurns = min(capacity, currentTurns + newTurns)
lastRegenerationAt += newTurns * regenerationInterval
```

כללים:

- שעון מקור אחד דרך `IClock`.
- אין drift: מקדמים את זמן ההתחדשות בכפולות מלאות, לא ל־`now`.
- כשהארנק מלא, אין לצבור מעבר לקיבולת.
- הרצף נשמר גם כשנגמרו התורות וגם בין sessions.
- שדרוג קיבולת אינו ממלא אוטומטית את הפער, אלא אם התצורה תחליט אחרת בעתיד.

## 2.4 תמריץ ללחוץ TOPPLE בלי ענישה

אסור שהאסטרטגיה היחידה תהיה לבנות לנצח. הפתרון הוא תמריצים חיוביים, לא מחיקה כפויה:

- פרסי הרצף הם `Potential` בלבד עד `TOPPLE`; אין הפסד אקראי, אך אין התקדמות בפועל בלי מימוש.
- `Topple Charge` מתקבל רק בהפלה תקינה.
- `Legacy` נאסף רק לאחר הפלה.
- יעד `Perfect Topple` נסגר ומתחדש רק בהפלה.
- `Topple Multiplier` מוגבל נבנה מסדרה של הפלות תקינות, לא מאורך אינסופי של רצף יחיד.
- רצף קצר מקבל Completion Bonus; רצף ארוך מקבל יותר הזדמנויות לשילובים ונדירות.
- הפלה של אבן אחת מותרת לצורך UX, אך אינה זכאית ל־Charge, Perfect bonus או Multiplier advancement. ערך `minimumQualifyingLength` ברירת מחדל: 5.
- אין hard cap עיצובי על אורך הרצף. קיימת תקרת בטיחות טכנית בתצורה, גבוהה ומוצגת מראש; באבטיפוס: 500.

נוסחת Charge ראשונית לבדיקה, לא איזון סופי:

```text
if sequenceLength < minimumQualifyingLength: charge = 0
else:
  completion = 5
  lengthScore = floor(sqrt(sequenceLength) * 2)
  qualityScore = comboTierPoints + min(chainDepth, 10)
  charge = min(chargeCapPerTopple, completion + lengthScore + qualityScore)
```

המטרה היא שארבע הפלות איכותיות של 25 אבנים יוכלו להתחרות בהפלה אחת של 100, אך לא להפוך spam של רצפים קצרים לאופטימלי. יש לאמת זאת בסימולציה לפני כוונון.

---

# 3. אבנים וכוחות

כל אבן מוגדרת בנתונים (`StoneDefinition`), לא ב־switch מפוזר. לכל אבן: `id`, `displayName`, `rarity`, `weight`, `unlockLevel`, `abilityId`, `visualToken`, `enabled`, `configVersion`.

## 3.1 קטלוג מתוכנן

| אבן | תפקיד | שלב |
|---|---|---|
| `Gold` | מעניקה מטבעות בסיסיים | MVP |
| `Gem` | מעניקה יהלומים/מטבע נדיר | MVP |
| `Lightning` | מכפילה/מפעילה אבנים זכאיות סמוכות לפי כלל נתונים | MVP |
| `Fire` | פיצוץ חיובי שמפעיל או מגביר שכנים | MVP |
| `Freeze` | שומר בונוס חיובי מוגבל להמשך הרצף או לרצף הבא | Phase 4 |
| `Magnet` | מושך/משכפל ערכי תגמול זכאים מהשכנים | Phase 4 |
| `Mystery` | בוחר תוצאה מתוך מאגר חיובי בלבד בזמן TOPPLE | MVP |
| `Wild` | משלים שילוב באופן שממקסם תגמול לפי tie-break דטרמיניסטי | MVP |
| `Chain` | מפעיל מחדש מספר מוגבל של אבנים קודמות | Phase 3 |
| `Legacy` | עשוי להפוך לפריט inventory אחרי TOPPLE | Phase 4 |
| `Splitter` | מפצל מסלול פיזי לשניים | Future בלבד |

## 3.2 Mystery — חוזה קשיח

`Mystery` לעולם אינה יכולה:

- לקחת מטבע, Gem, Charge או פריט.
- להקטין מכפיל.
- למחוק אבן, שילוב, Legacy או יעד.
- לתת “כלום”.
- להאריך cooldown.
- להמיר פרס מובטח לפרס קטן ממנו.

מאגר תוצאות לדוגמה:

- Coins bonus.
- Gems bonus.
- מכפיל חיובי לאבן זכאית.
- הפעלה חוזרת מוגבלת.
- `Legacy Fragment`.
- `Topple Charge` נוסף.

כל תוצאה כוללת `minimumValue > 0`. validator חייב לדחות תצורה עם תוצאה לא חיובית.

## 3.3 Wild — כלל הכרעה

בעת הערכת שילובים, `Wild` משובצת באפשרות שמניבה את ערך התגמול הכולל הגבוה ביותר. אם יש תיקו:

1. בחר כלל בעל `priority` נמוך יותר מספרית.
2. אחר כך `comboDefinitionId` בסדר לקסיקוגרפי.
3. אחר כך המיקום המוקדם ביותר ברצף.

כך replay של אותו run תמיד זהה.

## 3.4 Chain — הגנות מלולאה

- כל ability instance מופעל פעם אחת כברירת מחדל.
- `Chain` רשאית לבצע replay של עד 3 אבנים קודמות, לפי תצורה.
- `maxActivationDepth = 20`.
- `maxAbilityExecutions = 1,000` להפלה.
- `maxRewardEvents = 2,000` להפלה.
- כל אירוע כולל `sourceStoneId`, `targetStoneId`, `depth`, `ruleId`.
- בהגעה לתקרה אין כשל ואין איבוד פרס שכבר חושב; עוצרים יצירת אירועים חדשים, מסמנים `safetyLimitReached`, וממשיכים לסיכום.

---

# 4. מערכת שילובים

## 4.1 שלוש משפחות

1. **Collection Bonus** — כמות מאותו סוג בכל הרצף, ללא תלות ברציפות.
2. **Streak Bonus** — אבנים זהות או תואמות ברצף צמוד.
3. **Interaction Bonus** — צירוף/סדר בין סוגים שונים, לדוגמה `Fire + Gem` או `Lightning` ליד `Gold`.

## 4.2 כללים לדוגמה

- 3 `Gold` בכל הרצף: bonus קטן.
- 3 `Gold` צמודות: bonus גדול יותר.
- 5 `Gold` צמודות: tier נוסף.
- `Fire` ליד `Gem`: Gem burst חיובי.
- `Lightning` ליד `Gold`: multiplier חיובי.
- `Chain` אחרי שלוש אבנים: replay מוגבל.

אלה דוגמאות ראשוניות בלבד. ערכים ומקדמים בקובץ תצורה versioned.

## 4.3 סדר הערכה מחייב

1. טעינת snapshot של config version.
2. אימות רצף ושייכות לשחקן.
3. Resolve של תוצאות `Mystery` מה־RNG של ה־run.
4. בסיס תגמולים לכל אבן משמאל לימין.
5. Collection bonuses.
6. Streak bonuses.
7. Interaction bonuses.
8. תור ability events מסוג FIFO.
9. Legacy drops ו־Perfect Topple.
10. Caps, rounding ויצירת `RewardLedger`.
11. יצירת timeline חזותי מהאירועים שכבר חושבו.

אסור לאנימציה לחשב collision שמעניק reward. collision הוא ייצוג חזותי בלבד של אירוע שכבר נמצא ב־timeline.

---

# 5. אקראיות, עקביות והוגנות

## 5.1 מקור אקראיות

לכל פקודה נשמר `randomContextId`. ל־TOPPLE נוצר `runId` וזרם אקראיות דטרמיניסטי המבוסס על primitive קריפטוגרפי מובנה ומפתח שרת מקומי. אין `Math.random()` לחישוב תגמולים.

דרישות:

- אותו snapshot + config version + random context מניב אותו replay.
- הלקוח אינו שולח stone type או reward.
- הלקוח שולח intent בלבד: `PLACE` או `TOPPLE`.
- השרת/Host מחשב ומאשר.
- התוצאה נשמרת לפני הצגתה.
- `Skip` אינו קורא RNG נוסף.

## 5.2 Hybrid A+B

- בעת `PLACE` נקבע סוג האבן וכל הפוטנציאל הגלוי.
- בעת `TOPPLE` נפתרות רק וריאציות מותרות: עוצמת Fire, יעדי Lightning, תוצאת Mystery, drop חיובי.
- וריאציה אינה רשאית לבטל combo שכבר הוצג כהישג.
- Preview בממשק מציג טווח או “minimum guaranteed”, לא הבטחה שגויה.

## 5.3 Idempotency

כל mutation דורש `Idempotency-Key`.

- retry עם אותו key ואותו payload מחזיר אותה תשובה.
- אותו key עם payload שונה מחזיר `409`.
- double-click על TOPPLE לא מעניק פעמיים.
- אם התהליך נופל לאחר שמירה ולפני response, retry מחזיר את ה־run השמור.

---

# 6. Legacy והתקדמות בין רצפים

## 6.1 איפוס הרצף

אחרי TOPPLE מוצלח:

- כל האבנים ברצף הפעיל עוברות למצב `Consumed`.
- active sequence חדש וריק נוצר.
- אין העתקה של אבנים רגילות לרצף הבא.
- רק items/bonuses המוגדרים כ־Legacy או progression נשמרים.

## 6.2 Legacy inventory

דוגמאות:

- `GoldenLegacy`: בונוס Coins מוגבל.
- `LightningLegacy`: multiplier מוגבל.
- `WildLegacy`: תוספת קטנה למשקל Wild.
- `ChainLegacy`: replay נוסף אחד תחת caps.
- `LuckyLegacy`: סיכוי לבונוס חיובי נוסף.

ברירת מחדל: 3 slots פעילים. אפשר להחזיק יותר פריטים ב־inventory, אך להפעיל מספר מוגבל בכל רצף.

כללים:

- Loadout ננעל ב־PLACE הראשון של רצף.
- שינוי loadout מותר רק כשהרצף ריק.
- אין stack אינסופי.
- כל השפעה versioned ומופיעה ב־preview.

## 6.3 Perfect Topple

יעד נוצר רק מסוגי אבנים שכבר פתוחים, ולכן חייב להיות אפשרי. דוגמאות:

- לפחות 15 אבנים ושלוש Gold.
- שתי Fire סמוכות.
- ארבעה סוגים שונים.

היעד אינו פג באמצע רצף ואינו נהרס אם ממשיכים לבנות. מימושו דורש TOPPLE. לאחר מימוש, נוצר יעד חדש.

## 6.4 Topple Multiplier

- עולה רק בהפלה qualifying שהשיגה combo אחד לפחות.
- cap התחלתי: x1.5, מדרגות תצורה קטנות.
- אינו חל על כל סוג מטבע באופן גורף; `eligibleRewardTypes` בתצורה.
- אינו גדל בלי גבול ואינו מוכפל עם עצמו.
- באבטיפוס אינו יורד עקב כשל/המתנה; אפשר לאפס רק בהחלטת איזון עתידית מפורשת.

---

# 7. אנימציה וממשק

## 7.1 מסך יחיד באבטיפוס

- Header: תורות נוכחיות/קיבולת, שעון להתחדשות הבאה, Coins, Gems, Charge.
- Center: מסלול דומינו אופקי/מעוגל מבוסס Canvas 2D.
- Combo preview: שילובים שכבר הושגו ו־minimum guaranteed reward.
- Perfect Topple card.
- Primary buttons: `PLACE`, `TOPPLE`.
- Animation controls: `Normal`, `Fast`, `Skip`.
- Summary modal לאחר הפלה: פרסי בסיס, combos, chain events, Legacy, Charge, progression.

## 7.2 כללי UX

- `PLACE` disabled כשאין תורות או כשבקשה קודמת עדיין בטיפול.
- `TOPPLE` disabled כשהרצף ריק או בזמן mutation.
- לחיצה כפולה אינה שולחת שתי פעולות.
- לאחר network/local-host error מציגים retry בטוח עם אותו idempotency key.
- אין spinners אינסופיים; timeout מקומי מציג מצב recoverable.
- Preview מבדיל בין `Guaranteed` ל־`Possible Bonus`.
- `Mystery` מסומנת כהפתעה חיובית.

## 7.3 משכי אנימציה

- רצף רגיל: יעד 3–6 שניות.
- `Fast`: עד כ־40% מזמן Normal.
- `Skip`: מעבר מיידי לסיכום אחרי שהתוצאה התקבלה ונשמרה.
- רצפים ארוכים: virtualized timeline; לא ליצור DOM node לכל אבן.
- Canvas object pooling; אין ספריית פיזיקה ב־MVP.
- `prefers-reduced-motion` עובר אוטומטית ל־Fast/summary עדין.

## 7.4 נכסים ללא תלות

- אבנים: צורות Canvas/SVG מקוריות ופשוטות.
- צבעים: design tokens מקומיים.
- פונטים: system font stack בלבד.
- צלילים: כבויים כברירת מחדל; אם נדרשים, generated tones דרך Web Audio API בלבד באבטיפוס.
- אין תמונות, מוזיקה, פונט או icon pack חיצוניים.

---

# 8. ארכיטקטורה טכנית מומלצת

## 8.1 עיקרון בחירה

האישור הארגוני גובר על המלצה טכנולוגית. ברירת המחדל כאן מיועדת למזער dependencies: SDK ארגוני שכבר מותקן ומאושר, ספריות framework מובנות, JavaScript דפדפן ו־Canvas 2D. אין להניח שחבילה “חינמית” היא גם מאושרת.

## 8.2 מבנה Repository

```text
DominoRush/
├─ .github/
│  └─ copilot-instructions.md
├─ docs/
│  ├─ architecture.md
│  ├─ game-rules.md
│  ├─ adr/
│  └─ threat-model.md
├─ config/
│  ├─ game-config.v1.json
│  └─ game-config.schema.json
├─ src/
│  ├─ DominoRush.Domain/
│  ├─ DominoRush.Application/
│  ├─ DominoRush.Infrastructure/
│  └─ DominoRush.Server/
│     └─ wwwroot/
│        ├─ index.html
│        ├─ css/
│        └─ js/
├─ tests/
│  ├─ DominoRush.SpecRunner/
│  └─ scenarios/
├─ data/                 # gitignored runtime data
├─ scripts/
├─ DIRECTORY.PACKAGES.props  # רק אם מאושר ונדרש
├─ NuGet.config         # מקור פנימי בלבד, אם זה stack מאושר
├─ LICENSE_AND_APPROVALS.md
├─ THIRD_PARTY_NOTICES.md
├─ TASKS.md
└─ README.md
```

## 8.3 שכבות

### Domain

ללא I/O, HTTP, clock ממשי או UI. מכיל entities, value objects, reward reducer, combo evaluator, turn math ו־invariants.

### Application

Use cases: `GetBootstrapState`, `PlaceStone`, `ToppleSequence`, `SetLegacyLoadout`, `GetToppleReplay`, `ValidateConfig`.

### Infrastructure

מימושי `IGameRepository`, `IClock`, `IRandomStreamFactory`, file persistence, locks ו־atomic writes.

### Server

HTTP API, validation, idempotency middleware, static-file hosting, CSP ו־error mapping.

### Web

HTML/CSS/JavaScript modules ללא build chain חיצוני. Canvas renderer מקבל timeline מוכן.

## 8.4 Persistence לאבטיפוס

`FileGameRepository` הוא ברירת המחדל כדי לא להכניס Database dependency לא מאושרת.

- JSON versioned, קובץ state לכל player מקומי.
- כתיבה לקובץ זמני, flush, ואז atomic rename.
- backup אחרון אחד.
- lock לכל player.
- schema migration מפורשת.
- אין לשמור secrets ב־repository.

זהו פתרון לאבטיפוס יחיד/צוות קטן בלבד. לפני multi-user production יש לממש adapter למסד נתונים מאושר ארגונית. מועמדים חינמיים אינם נחשבים מאושרים עד השלמת workflow פנימי.

## 8.5 Host modes

1. `LocalPrototype`: Server רץ על `localhost`, משתמש יחיד, ללא דומיין וללא אינטרנט.
2. `InternalShared`: שרת ברשת פנימית, DNS ותעודה ארגוניים, auth מאושר.
3. `ExternalProduction`: מחוץ להיקף; דורש hosting, domain, certificates, privacy, legal, security ותקציב. אין הבטחה שהוא יהיה חינמי.

---

# 9. מודל נתונים

## 9.1 ישויות עיקריות

### PlayerState

- `playerId`
- `revision`
- `createdAt`
- `wallet`
- `turnWallet`
- `activeSequenceId`
- `progression`
- `inventory`
- `legacyLoadout`
- `perfectTopple`
- `configVersion`

### TurnWallet

- `current`
- `capacity`
- `regenerationIntervalSeconds`
- `lastRegenerationAt`

### ActiveSequence

- `sequenceId`
- `createdAt`
- `status` (`Building`, `Toppling`, `Consumed`)
- `stones[]`
- `lockedLegacyLoadout`
- `preview`

### PlacedStone

- `instanceId`
- `definitionId`
- `position`
- `placedAt`
- `placeCommandId`
- `visibleAttributes`
- `hiddenResolutionToken` (ל־Mystery; לא נשלח ללקוח)

### ToppleRun

- `runId`
- `playerId`
- `sequenceId`
- `stateRevisionBefore`
- `stateRevisionAfter`
- `configVersion`
- `randomContextId`
- `outcomeHash`
- `rewardLedger`
- `abilityEvents`
- `animationTimeline`
- `safetyLimitReached`
- `createdAt`

### RewardLedgerEntry

- `entryId`
- `rewardType`
- `amount`
- `sourceType`
- `sourceId`
- `ruleId`
- `isGuaranteed`

### Config

- stone definitions
- draw weights
- combo definitions
- ability definitions
- reward tables
- caps
- turn rules
- progression rules
- animation mapping

## 9.2 Invariants

- turns תמיד בין 0 ל־capacity.
- positions ייחודיים ורציפים.
- רצף `Consumed` אינו ניתן להפלה שוב.
- ledger amount תמיד חיובי.
- Mystery result תמיד מתוך allowlist חיובי.
- אותו command id אינו משנה מצב פעמיים.
- balance אינו שלילי.
- config version של run אינו משתנה לאחר יצירתו.
- reward ledger sum תואם לשינוי הארנק.

---

# 10. API פנימי

Prefix: `/api/v1`.

## GET `/bootstrap`

מחזיר state לתצוגה, server time, turn wallet לאחר regeneration, active sequence, preview, progression ו־feature flags.

## POST `/place`

Headers: `Idempotency-Key`.

Request:

```json
{ "expectedRevision": 12 }
```

Response:

```json
{
  "revision": 13,
  "turnWallet": { "current": 17, "capacity": 30, "nextTurnAt": "..." },
  "placedStone": { "instanceId": "...", "definitionId": "Gold", "position": 18 },
  "sequencePreview": { "length": 19, "guaranteed": [], "possible": [] }
}
```

## POST `/topple`

Headers: `Idempotency-Key`.

Request:

```json
{ "expectedRevision": 13, "sequenceId": "...", "animationMode": "Normal" }
```

`animationMode` משפיע רק על presentation metadata, לא על reward.

Response כולל `runId`, ledger summary, Charge, Legacy changes, timeline ו־new empty sequence.

## GET `/topples/{runId}`

מחזיר replay שמור; אין RNG חדש.

## PUT `/legacy-loadout`

מותר רק כאשר active sequence ריק. דורש expected revision ו־idempotency.

## POST `/admin/config/validate`

זמין רק ב־development local. מחזיר שגיאות schema/invariants, כולל Mystery positivity ו־impossible Perfect targets.

## Error model

- `400` validation.
- `404` entity absent.
- `409` revision/idempotency conflict.
- `422` valid request but game rule prevents action.
- `500` generic correlation id; אין stack trace ללקוח.

---

# 11. אבטחה, פרטיות וציות

## 11.1 ללא רשת חיצונית

- אין CDN, analytics, telemetry, ads, remote config, web fonts, crash SaaS או URLs חיצוניים.
- CSP: `default-src 'self'`; חריגים רק אם מאושרים ומתועדים.
- `connect-src 'self'`.
- build חייב להצליח כשהמחשב מנותק.
- package sources חיצוניים מנוטרלים; אם נעשה שימוש ב־package manager, המקור היחיד הוא repository פנימי מאושר.
- אין post-install scripts לא מוכרים.

## 11.2 ניהול OSS ותלויות

- “חינם” אינו מספיק. כל component דורש רישיון תואם ואישור ארגוני.
- כל dependency נרשמת ב־`LICENSE_AND_APPROVALS.md`: שם, גרסה, מקור פנימי, רישיון, שימוש, owner, סטטוס approval, hash.
- אין package עם סטטוס אחר מ־`APPROVED` ב־main branch.
- תרומה חזרה לפרויקט OSS מחוץ לחברה אינה חלק מהעבודה ודורשת אישור נפרד מראש.
- נכסים אמנותיים כפופים לאותו תהליך כמו קוד.

## 11.3 Secure development

- Threat model ראשוני לפני מעבר ל־InternalShared.
- validation בצד השרת לכל intent.
- optimistic concurrency עם revision.
- audit events למוטציות כלכלה.
- secrets מחוץ ל־source control.
- security headers.
- SAST/SCA וכלי סריקה — רק כלים ארגוניים מאושרים.
- vulnerability triage ו־remediation לפני release.
- אין PII באבטיפוס; `playerId` מקומי אקראי.

## 11.4 Domain ו־hosting

- `localhost` אינו דורש דומיין.
- InternalShared משתמש ב־DNS ותעודה שמוקצים על ידי הארגון; אין להמציא “דומיין חינמי”.
- public domain, public hosting, app-store accounts ותעודות מסוימות עלולים לעלות כסף. הם אינם תנאי ל־MVP ואינם נכללים בהבטחת “חינם”.

---

# 12. תצורה וגרסאות

`game-config.v1.json` כולל `configVersion` בלתי משתנה. שינוי איזון יוצר version חדש.

Validator בודק:

- weights חיוביים וסכומם תקין.
- כל ability reference קיים.
- unlock levels תקינים.
- reward amounts חיוביים.
- Mystery pool לא ריק וכולו חיובי.
- combo rules לא סותרים IDs.
- caps גדולים מאפס.
- Perfect target ניתן לביצוע לפי האבנים הפתוחות.
- אין multiplier אינסופי או recursion ללא cap.

Run קיים תמיד משוחזר עם config version המקורי שלו.

---

# 13. בדיקות קבלה קריטיות

## 13.1 Turn tests

- בדיוק 179 שניות: אין תור חדש.
- 180 שניות: תור אחד.
- זמן ארוך: לא עוברים capacity.
- שעון חוזר אחורה: אין זיכוי שלילי ואין corruption.
- restart: אותו מצב התחדשות.

## 13.2 PLACE tests

- תור אחד נצרך בדיוק.
- ללא תורות: אין שינוי.
- retry זהה: אותה אבן ואותו revision.
- key זהה + payload שונה: conflict.
- stone draw מכבד unlocks ו־weights.

## 13.3 TOPPLE tests

- רצף ריק נדחה.
- rewards מוענקים פעם אחת.
- sequence מתאפס רק לאחר ledger commit.
- replay זהה לתוצאה המקורית.
- Normal/Fast/Skip מניבים אותו outcome hash.
- config version נשמר.
- כשל באמצע כתיבה אינו יוצר balance חלקי.

## 13.4 Mystery tests

- 100,000 resolutions סימולטיביים: אין amount <= 0.
- אין event מסוג debit/delete/decrease.
- כל result נמצא ב־allowlist.
- minimum guaranteed reward אינו קטן לאחר resolution.

## 13.5 Combo/Chain tests

- Collection, Streak ו־Interaction נבדקים בנפרד ובשילוב.
- Wild tie-break דטרמיניסטי.
- Chain אינו יוצר לולאה אינסופית.
- safety cap מסיים run באופן תקין.
- rounding עקבי במספרים גדולים.

## 13.6 Incentive simulation

להריץ לפחות 100,000 מחזורים עם seeds קבועים ולהשוות:

- 1×100 stones.
- 2×50.
- 4×25.
- 10×10.
- spam של 1–4.

תנאי קבלה ראשוני:

- spam מתחת ל־minimum אינו הדרך הטובה ל־Charge.
- אין אסטרטגיה אחת שמנצחת בכל מדד.
- רצף ארוך מעניק פוטנציאל נדיר; הפלות בינוניות מעניקות התקדמות תכופה.

## 13.7 Offline/build tests

- נתק רשת והרצת restore/build/test מהמקורות הפנימיים/Cache המאושר.
- grep על repository: אין `http://` או `https://` בקוד runtime, מלבד תיעוד פנימי מאושר.
- אין CDN או remote font.
- כל dependency מופיעה ברשימת האישורים.

## 13.8 Performance

- bootstrap מקומי < 500ms במחשב היעד.
- PLACE response < 200ms p95 מקומי.
- TOPPLE של 500 אבנים מחושב < 1s p95 ללא render.
- Canvas שומר על UI responsive; `Skip` מיידי לאחר קבלת response.
- אין גידול זיכרון בין 100 topples רצופים.

---

# 14. תכנית ביצוע מדורגת

## Phase 0 — Guardrails ו־Skeleton

תוצרים:

- repository structure.
- build offline.
- `LICENSE_AND_APPROVALS.md`, `THIRD_PARTY_NOTICES.md`.
- config schema + validator ראשוני.
- Domain project ללא dependencies חיצוניות.
- CI script מקומי שמריץ build, tests, dependency audit ו־URL scan.

Exit criteria: build נקי ללא גישה לאינטרנט וללא dependency לא מאושרת.

## Phase 1 — Vertical Slice: PLACE → TOPPLE

מימוש מינימלי:

- turn wallet.
- Gold, Gem, Mystery.
- active sequence.
- PLACE.
- TOPPLE דטרמיניסטי.
- file persistence.
- API.
- UI בסיסי עם שני כפתורים.
- summary, Normal ו־Skip.

Exit criteria: אפשר לבנות, לסגור, לפתוח מחדש, להמשיך רצף, להפיל, לקבל reward פעם אחת ולראות replay.

## Phase 2 — Combos ו־Preview

- Collection.
- Streak.
- Interaction.
- Wild.
- guaranteed/possible preview.
- config versioning.

Exit criteria: scenario matrix מלא ודטרמיניסטי.

## Phase 3 — Chain reactions ואנימציה

- Fire, Lightning, Chain.
- ability event queue + caps.
- Canvas timeline.
- Fast mode.
- long-sequence virtualization.

Exit criteria: 500 אבנים ללא loop, freeze או reward duplication.

## Phase 4 — Progression

- Topple Charge.
- Perfect Topple.
- Legacy inventory + 3-slot loadout.
- capacity upgrades.
- Freeze, Magnet, Legacy stones.
- Topple Multiplier capped.

Exit criteria: סימולציית incentive מראה trade-off אמיתי בין קצר/בינוני/ארוך.

## Phase 5 — Hardening

- threat model.
- security headers.
- audit ledger.
- backup/recovery.
- accessibility.
- 100-cycle playtest instrumentation מקומי בלבד.
- balance report.

Exit criteria: אין blocker אבטחה, רישוי, idempotency או שחזור.

## Phase 6 — Internal Shared Pilot

רק לאחר אישורים:

- database adapter מאושר.
- internal authentication.
- internal DNS/certificate.
- concurrency/load testing.
- deployment package ו־rollback.

## Future

קווסטים, עונות, קבוצות, אירועים, skill side-game, Splitter ונתיבים מתפצלים. כל אחד מאחורי feature flag ו־ADR נפרד.

---

# 15. Definition of Done

משימה נחשבת גמורה רק אם:

- behavior תואם למסמך ול־acceptance tests.
- tests עוברים offline.
- אין dependency חדשה לא מתועדת.
- אין network call חיצונית.
- errors אינם חושפים פרטים רגישים.
- mutation idempotent.
- config אינו hard-coded.
- documentation עודכנה.
- gameplay result זהה בכל animation mode.
- Mystery נשארת חיובית בלבד.

---

# 16. שאלות פתוחות שאינן חוסמות Phase 1

יש להשאיר בתצורה/ADR, לא לנחש:

1. שם סופי ומיתוג.
2. ערכי reward וכלכלה סופיים.
3. האם Gems הם מטבע נפרד או placeholder.
4. אילו SDK/framework/database/testing tools אושרו בפועל ביחידה.
5. האם האבטיפוס משתמש ב־Host מקומי או שרת פנימי.
6. מדיניות auth ב־InternalShared.
7. תקרת רצף מוצרית לאחר playtest.
8. כללי decay אפשריים למכפיל בעתיד — כרגע אין decay.
9. קווסטים/עונות/קבוצות ומשחק צדדי — לאחר הוכחת הליבה.

Phase 1 חייב לעבוד גם בלי תשובות ל־1–3 ו־5–9. שאלה 4 היא שער ארגוני: אם הטכנולוגיה אינה מאושרת, משתמשים רק ברכיבים שכבר אושרו או עוצרים לבקשת אישור.

---

# 17. Prompt התחלתי ל‑Copilot Chat

```text
Read COPILOT_BUILD_SPEC_HE.md, .github/copilot-instructions.md, TASKS.md and LICENSE_AND_APPROVALS.md completely.
Implement Phase 0 and then the smallest Phase 1 vertical slice.
Do not access the internet and do not add any package, CDN, font, image, service or tool that is not already marked APPROVED.
Use the installed company-approved SDK only. If it cannot satisfy the spec with built-in framework capabilities, stop and add a PENDING approval entry rather than downloading anything.
Keep game resolution server/host authoritative, deterministic and idempotent. PLACE consumes exactly one turn. TOPPLE is free, commits rewards once, resets the active sequence, and returns a saved animation timeline. Mystery outcomes must always be strictly positive.
Start by producing a file-by-file implementation plan mapped to acceptance tests. Then create the repository skeleton, domain model, config schema, deterministic reducer, file repository, API, minimal static UI and spec runner. Run all offline checks and report exact results and unresolved approval gates.
```

---

# 18. Checklist לשלוש ביקורות השלמות

## ביקורת 1 — החלטות המשחק

- [x] דומינו נבחר כמנוע הראשי.
- [x] PLACE/TOPPLE.
- [x] תורות מתחדשות, דוגמת 3 דקות וקיבולת משתדרגת.
- [x] רצף נשמר עד החלטת השחקן.
- [x] איפוס רצף לאחר TOPPLE.
- [x] השפעה מרצף קודם דרך Legacy/progression.
- [x] Collection/Streak/Interaction.
- [x] Chain reactions.
- [x] Hybrid rewards: פוטנציאל ב־PLACE, חשיפה ב־TOPPLE.
- [x] Mystery חיובית בלבד.
- [x] Normal/Fast/Skip.
- [x] Splitter וקווסטים נשמרו לעתיד.

## ביקורת 2 — מניעת “רצף אינסופי תמיד עדיף”

- [x] פרסים מתממשים רק ב־TOPPLE.
- [x] Charge, Perfect Topple, Legacy ו־Multiplier דורשים TOPPLE.
- [x] minimum qualifying length חוסם spam.
- [x] רצף ארוך נשאר אפשרי ומקבל יתרון שונה.
- [x] אין מחיקה כפויה או Mystery שלילית.

## ביקורת 3 — סביבת Elbit, חינם ורישוי

- [x] אין אינטרנט/CDN/SaaS.
- [x] אין חבילה לא מאושרת.
- [x] Prototype ללא database חיצוני וללא domain.
- [x] adapter למסד מאושר בעתיד.
- [x] inventory ורישוי לכל dependency/asset.
- [x] gate לאישור OSS ואבטחת פיתוח.
- [x] build/test offline.

סוף מפרט.