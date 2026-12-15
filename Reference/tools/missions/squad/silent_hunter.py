# Writes Resources/GoF2Base/events/silent_hunter.gof2mission.bytes: python -I silent_hunter.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

COR = "terran male Agent Corvin"
WHI = "vossk male Agent Whisper"

title = L("Silent Hunter", "الصياد الصامت", "Stiller Jäger", "Cazador silencioso", "Chasseur silencieux", "ख़ामोश शिकारी", "Cacciatore silenzioso",
          "沈黙の狩人", "침묵의 사냥꾼", "Stille jager", "Cichy łowca", "Caçador silencioso", "Тихий охотник", "无声猎手")
offer = L(
    "A Vossk spy is hiding aboard one of the freighters in this orbit, waiting for a ride out. I don't know which. Lock on to each freighter until your scanner finds the one that doesn't add up, then make sure it never leaves. A squad covers the freighters faster.",
    "جاسوس فوسك يختبئ على متن إحدى سفن الشحن في هذا المدار بانتظار طريق للخروج. لا أعرف أيها. ثبّت قفلك على كل سفينة حتى يجد ماسحك تلك التي لا يستقيم أمرها، ثم تأكد أنها لن تغادر أبدًا. السرب يغطي السفن أسرع.",
    "Ein Vossk-Spion versteckt sich auf einem der Frachter in diesem Orbit und wartet auf eine Mitfahrgelegenheit. Ich weiß nicht, auf welchem. Schalte jeden Frachter auf, bis dein Scanner den findet, der nicht passt, und sorg dafür, dass er nie abfliegt. Eine Staffel deckt die Frachter schneller ab.",
    "Un espía vossk se esconde a bordo de uno de los cargueros de esta órbita, esperando un viaje de salida. No sé cuál. Fija el blanco en cada carguero hasta que tu escáner encuentre el que no cuadra, y asegúrate de que nunca se vaya. Un escuadrón cubre los cargueros más rápido.",
    "Un espion vossk se cache à bord d'un des cargos de cette orbite, en attendant de quoi partir. Je ne sais pas lequel. Verrouille chaque cargo jusqu'à ce que ton scanner trouve celui qui cloche, puis assure-toi qu'il ne reparte jamais. Un escadron couvre les cargos plus vite.",
    "इस कक्षा के एक मालवाहक पर एक वॉस्क जासूस छिपा है, निकलने के मौक़े का इंतज़ार करता हुआ। मुझे नहीं पता किस पर। हर मालवाहक को लॉक करो जब तक तुम्हारा स्कैनर वह न ढूँढ ले जो मेल नहीं खाता, फिर पक्का करो कि वह कभी न निकले। स्क्वॉड मालवाहकों को जल्दी जाँच लेता है।",
    "Una spia vossk si nasconde a bordo di uno dei cargo di quest'orbita, in attesa di un passaggio. Non so quale. Aggancia ogni cargo finché lo scanner non trova quello che non quadra, poi assicurati che non parta mai. Una squadriglia copre i cargo più in fretta.",
    "この軌道の貨物船のどれかにヴォスクのスパイが潜み、脱出の便を待っている。どれかは分からない。スキャナーが辻褄の合わない一隻を見つけるまで、一隻ずつロックオンしろ。そして決して逃がすな。部隊なら早く調べられる。",
    "이 궤도의 화물선 중 하나에 보스크 첩자가 숨어 탈출할 기회를 노리고 있다. 어느 배인지는 모른다. 스캐너가 앞뒤가 안 맞는 배를 찾을 때까지 하나씩 조준 고정해라. 그리고 절대 못 떠나게 해라. 편대라면 더 빨리 훑을 수 있다.",
    "Een Vossk-spion verstopt zich aan boord van een van de vrachtschepen in deze baan, wachtend op een lift naar buiten. Ik weet niet welk. Richt op elk vrachtschip tot je scanner het schip vindt dat niet klopt, en zorg dat het nooit vertrekt. Een eskader heeft de schepen sneller gecontroleerd.",
    "Szpieg Vossków ukrywa się na pokładzie jednego z frachtowców na tej orbicie, czekając na transport. Nie wiem na którym. Namierzaj każdy frachtowiec, aż skaner znajdzie ten, który się nie zgadza, a potem dopilnuj, żeby nigdy nie odleciał. Eskadra sprawdzi frachtowce szybciej.",
    "Um espião vossk está escondido a bordo de um dos cargueiros desta órbita, esperando uma carona para fora. Não sei qual. Trave a mira em cada cargueiro até seu scanner achar o que não bate, e garanta que ele nunca saia. Um esquadrão cobre os cargueiros mais rápido.",
    "На одном из грузовиков этой орбиты прячется восский шпион и ждёт, чтобы выбраться. Я не знаю, на каком. Бери каждый грузовик в захват, пока сканер не найдёт тот, что не сходится, а потом позаботься, чтобы он никуда не ушёл. Звено проверит грузовики быстрее.",
    "有个沃斯克间谍藏在这条轨道上的某艘货船里，等着溜出去。我不知道是哪艘。逐一锁定货船，直到你的扫描器找出不对劲的那艘，然后确保它永远走不了。小队查得更快。")
d1 = L("Four freighters, one spy. Lock on to each and let your scanner read it. The spy's ship will give itself away.",
       "أربع سفن شحن، وجاسوس واحد. ثبّت القفل على كل منها ودع ماسحك يقرأها. سفينة الجاسوس ستفضح نفسها.",
       "Vier Frachter, ein Spion. Schalte jeden auf und lass deinen Scanner ihn lesen. Das Schiff des Spions wird sich verraten.",
       "Cuatro cargueros, un espía. Fija el blanco en cada uno y deja que tu escáner lo lea. La nave del espía se delatará.",
       "Quatre cargos, un espion. Verrouille chacun et laisse ton scanner le lire. Le vaisseau de l'espion se trahira.",
       "चार मालवाहक, एक जासूस। हर एक को लॉक करो और स्कैनर को पढ़ने दो। जासूस का जहाज़ ख़ुद को उजागर कर देगा।",
       "Quattro cargo, una spia. Aggancia ognuno e lascia che lo scanner lo legga. La nave della spia si tradirà.",
       "貨物船四隻、スパイ一人。一隻ずつロックしてスキャナーに読ませろ。スパイの船は尻尾を出す。",
       "화물선 넷, 첩자 하나. 하나씩 조준 고정하고 스캐너가 읽게 해라. 첩자의 배는 스스로 정체를 드러낼 거다.",
       "Vier vrachtschepen, één spion. Richt op elk en laat je scanner het lezen. Het schip van de spion verraadt zichzelf.",
       "Cztery frachtowce, jeden szpieg. Namierz każdy i pozwól skanerowi go odczytać. Statek szpiega sam się zdradzi.",
       "Quatro cargueiros, um espião. Trave em cada um e deixe o scanner ler. A nave do espião vai se entregar.",
       "Четыре грузовика, один шпион. Бери каждый в захват и дай сканеру прочитать. Корабль шпиона сам себя выдаст.",
       "四艘货船，一个间谍。逐一锁定，让扫描器读取。间谍的船会自己露馅。")
d2 = L("Don't shoot the freighters. They're honest traders, mostly.", "لا تطلق النار على سفن الشحن. إنهم تجار شرفاء، في الغالب.",
       "Schieß nicht auf die Frachter. Das sind ehrliche Händler, größtenteils.", "No dispares a los cargueros. Son comerciantes honrados, casi todos.",
       "Ne tire pas sur les cargos. Ce sont d'honnêtes marchands, en majorité.", "मालवाहकों पर गोली मत चलाना। वे ईमानदार व्यापारी हैं, ज़्यादातर।",
       "Non sparare ai cargo. Sono mercanti onesti, perlopiù.", "貨物船を撃つなよ。ほとんどは真っ当な商人だ。", "화물선은 쏘지 마라. 대부분은 정직한 상인이다.",
       "Schiet niet op de vrachtschepen. Het zijn eerlijke handelaren, meestal.", "Nie strzelaj do frachtowców. To uczciwi handlarze, przeważnie.",
       "Não atire nos cargueiros. São comerciantes honestos, a maioria.", "Не стреляй по грузовикам. Это честные торговцы, по большей части.", "别打货船。他们大多是正经商人。")
o_launch = L("Launch and find the freighters", "انطلق وابحث عن سفن الشحن", "Starte und finde die Frachter", "Despega y encuentra los cargueros", "Décolle et trouve les cargos",
             "उड़ान भरो और मालवाहक ढूँढो", "Decolla e trova i cargo", "発進して貨物船を見つけよ", "출격해서 화물선을 찾아라", "Vertrek en vind de vrachtschepen",
             "Wystartuj i znajdź frachtowce", "Decole e encontre os cargueiros", "Взлетай и найди грузовики", "起飞寻找货船")
o_scan = L("Lock on to the freighters to scan them", "ثبّت القفل على سفن الشحن لمسحها", "Schalte die Frachter auf, um sie zu scannen", "Fija el blanco en los cargueros para escanearlos",
           "Verrouille les cargos pour les scanner", "स्कैन करने के लिए मालवाहकों को लॉक करो", "Aggancia i cargo per scansionarli", "貨物船をロックオンしてスキャンせよ",
           "화물선을 조준 고정해 스캔하라", "Richt op de vrachtschepen om ze te scannen", "Namierz frachtowce, by je zeskanować", "Trave nos cargueiros para escaneá-los",
           "Бери грузовики в захват для сканирования", "锁定货船进行扫描")
r_r1 = L("Alpha and Beta are yours.", "ألفا وبيتا لك.", "Alpha und Beta gehören dir.", "Alfa y Beta son tuyos.", "Alpha et Bêta sont pour toi.", "अल्फ़ा और बीटा तुम्हारे हैं।",
         "Alfa e Beta sono tuoi.", "アルファとベータはお前の担当だ。", "알파와 베타는 네 담당이다.", "Alfa en Bèta zijn van jou.", "Alfa i Beta są twoje.", "Alfa e Beta são seus.",
         "Альфа и Бета — твои.", "阿尔法和贝塔归你。")
r_r2 = L("Gamma and Delta are yours.", "غاما ودلتا لك.", "Gamma und Delta gehören dir.", "Gamma y Delta son tuyos.", "Gamma et Delta sont pour toi.", "गामा और डेल्टा तुम्हारे हैं।",
         "Gamma e Delta sono tuoi.", "ガンマとデルタはお前の担当だ。", "감마와 델타는 네 담당이다.", "Gamma en Delta zijn van jou.", "Gamma i Delta są twoje.", "Gama e Delta são seus.",
         "Гамма и Дельта — твои.", "伽马和德尔塔归你。")
r_clean = L("That one's clean. Next.", "هذه نظيفة. التالية.", "Der ist sauber. Nächster.", "Ese está limpio. El siguiente.", "Celui-là est propre. Suivant.", "वह साफ़ है। अगला।",
            "Quello è pulito. Il prossimo.", "そいつはシロだ。次。", "그건 깨끗하다. 다음.", "Die is schoon. Volgende.", "Ten jest czysty. Następny.", "Esse está limpo. Próximo.",
            "Этот чист. Следующий.", "这艘没问题。下一艘。")
r_found = L("That's it! The transponder is fake. It's launching a hidden ship!", "هذه هي! جهاز الإرسال مزيف. إنها تطلق سفينة مخفية!",
            "Das ist er! Der Transponder ist gefälscht. Er startet ein verstecktes Schiff!", "¡Es ese! El transpondedor es falso. ¡Está lanzando una nave oculta!",
            "C'est lui ! Le transpondeur est faux. Il lance un vaisseau caché !", "यही है! ट्रांसपोंडर नक़ली है। वह एक छिपा जहाज़ छोड़ रहा है!",
            "È lui! Il transponder è falso. Sta lanciando una nave nascosta!", "そいつだ！トランスポンダーが偽物だ。隠し船を出してくるぞ！",
            "저거다! 트랜스폰더가 가짜야. 숨겨둔 배를 내보내고 있어!", "Dat is hem! De transponder is nep. Hij lanceert een verborgen schip!",
            "To ten! Transponder jest fałszywy. Wypuszcza ukryty statek!", "É esse! O transponder é falso. Está lançando uma nave escondida!",
            "Это он! Транспондер поддельный. Он выпускает скрытый корабль!", "就是它！应答器是假的。它在放出一艘隐藏的船！")
v_whisper = L("Found out. No matter. My escort will cover me to the jump point.", "انكشفت. لا يهم. مرافقيّ سيغطونني حتى نقطة القفز.",
              "Entdeckt. Egal. Meine Eskorte deckt mich bis zum Sprungpunkt.", "Descubierto. No importa. Mi escolta me cubrirá hasta el punto de salto.",
              "Démasqué. Peu importe. Mon escorte me couvrira jusqu'au point de saut.", "पकड़ा गया। कोई बात नहीं। मेरे रक्षक मुझे जंप पॉइंट तक ढक लेंगे।",
              "Scoperto. Non importa. La mia scorta mi coprirà fino al punto di salto.", "見破られたか。構わん。護衛がジャンプポイントまで援護する。",
              "들켰군. 상관없다. 호위대가 점프 지점까지 엄호할 것이다.", "Ontdekt. Maakt niet uit. Mijn escorte dekt me tot het sprongpunt.",
              "Zdemaskowany. Nieważne. Eskorta osłoni mnie do punktu skoku.", "Descoberto. Não importa. Minha escolta me cobre até o ponto de salto.",
              "Раскрыт. Неважно. Эскорт прикроет меня до точки прыжка.", "被发现了。无所谓。我的护卫会掩护我到跃迁点。")
o_kill = L("Destroy the spy ship before it reaches the jump point", "دمّر سفينة الجاسوس قبل أن تصل إلى نقطة القفز", "Zerstöre das Spionschiff, bevor es den Sprungpunkt erreicht",
           "Destruye la nave del espía antes de que llegue al punto de salto", "Détruis le vaisseau espion avant qu'il atteigne le point de saut",
           "जासूसी जहाज़ को जंप पॉइंट तक पहुँचने से पहले नष्ट करो", "Distruggi la nave spia prima che raggiunga il punto di salto",
           "ジャンプポイントに着く前にスパイ船を破壊せよ", "점프 지점에 닿기 전에 첩자의 배를 파괴하라", "Vernietig het spionageschip voor het het sprongpunt bereikt",
           "Zniszcz statek szpiega, zanim dotrze do punktu skoku", "Destrua a nave do espião antes que chegue ao ponto de salto",
           "Уничтожь корабль шпиона до точки прыжка", "在间谍船到达跃迁点前摧毁它")
f_escaped = L("The spy escaped.", "هرب الجاسوس.", "Der Spion ist entkommen.", "El espía escapó.", "L'espion s'est échappé.", "जासूस बच निकला।", "La spia è fuggita.",
              "スパイに逃げられた。", "첩자가 달아났다.", "De spion is ontsnapt.", "Szpieg uciekł.", "O espião escapou.", "Шпион ушёл.", "间谍逃走了。")
f_lost = L("The spy was lost before identification.", "فُقد الجاسوس قبل التعرف عليه.", "Der Spion ging vor der Identifizierung verloren.",
           "Se perdió al espía antes de identificarlo.", "L'espion a été perdu avant son identification.", "पहचान से पहले ही जासूस खो गया।",
           "La spia è stata persa prima di essere identificata.", "特定する前にスパイを見失った。", "신원을 확인하기 전에 스파이를 놓쳤습니다.",
           "De spion ging verloren vóór de identificatie.", "Utracono szpiega przed identyfikacją.", "O espião foi perdido antes da identificação.",
           "Шпион потерян до опознания.", "在确认身份前失去了间谍的踪迹。")
f_shot = L("You destroyed an innocent freighter.", "لقد دمّرت سفينة شحن بريئة.", "Du hast einen unschuldigen Frachter zerstört.", "Destruiste un carguero inocente.",
           "Tu as détruit un cargo innocent.", "तुमने एक बेगुनाह मालवाहक नष्ट कर दिया।", "Hai distrutto un cargo innocente.", "無実の貨物船を破壊してしまった。",
           "무고한 화물선을 파괴했다.", "Je hebt een onschuldig vrachtschip vernietigd.", "Zniszczyłeś niewinny frachtowiec.", "Você destruiu um cargueiro inocente.",
           "Ты уничтожил невинный грузовик.", "你击毁了一艘无辜的货船。")
r_win = L("Spy down. Whatever it was carrying is space dust now. Good hunting.", "سقط الجاسوس. كل ما كان يحمله صار غبارًا فضائيًا الآن. صيد موفق.",
          "Spion erledigt. Was er dabeihatte, ist jetzt Weltraumstaub. Gute Jagd.", "Espía abatido. Lo que llevara ahora es polvo espacial. Buena caza.",
          "Espion abattu. Ce qu'il transportait n'est plus que poussière. Bonne chasse.", "जासूस ढेर। वह जो भी ले जा रहा था, अब अंतरिक्ष की धूल है। अच्छा शिकार।",
          "Spia abbattuta. Qualunque cosa portasse ora è polvere spaziale. Buona caccia.", "スパイ撃墜。運んでいたものは今や宇宙の塵だ。いい狩りだった。",
          "첩자 격추. 뭘 싣고 있었든 이제 우주 먼지다. 좋은 사냥이었다.", "Spion neer. Wat hij ook bij zich had, is nu ruimtestof. Goede jacht.",
          "Szpieg zestrzelony. Cokolwiek wiózł, jest teraz kosmicznym pyłem. Dobre łowy.", "Espião abatido. O que ele carregava agora é poeira espacial. Boa caçada.",
          "Шпион сбит. Что бы он ни вёз, теперь это космическая пыль. Хорошая охота.", "间谍被击落。它带的东西现在都成了太空尘埃。猎得好。")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")
d_end = L("Vossk Intelligence just lost a very expensive agent. Here's your fee. We never met.", "استخبارات الفوسك خسرت للتو عميلًا باهظ الثمن. هذه أتعابك. لم نلتقِ قط.",
          "Der Vossk-Geheimdienst hat gerade einen sehr teuren Agenten verloren. Hier ist dein Honorar. Wir sind uns nie begegnet.",
          "La inteligencia vossk acaba de perder un agente muy caro. Aquí tienes tus honorarios. Nunca nos conocimos.",
          "Le renseignement vossk vient de perdre un agent très coûteux. Voici tes honoraires. On ne s'est jamais vus.",
          "वॉस्क ख़ुफ़िया ने अभी एक बहुत महँगा एजेंट खो दिया। यह रही तुम्हारी फ़ीस। हम कभी नहीं मिले।",
          "L'intelligence vossk ha appena perso un agente molto costoso. Ecco il tuo compenso. Non ci siamo mai visti.",
          "ヴォスク情報部はとても高くつく工作員を失った。これが報酬だ。俺たちは会っていない。",
          "보스크 정보부가 방금 아주 비싼 요원을 잃었다. 여기 보수다. 우린 만난 적 없다.",
          "De Vossk-inlichtingendienst is net een heel dure agent kwijt. Hier is je honorarium. We hebben elkaar nooit gezien.",
          "Wywiad Vossków właśnie stracił bardzo drogiego agenta. Oto twoje honorarium. Nigdy się nie spotkaliśmy.",
          "A inteligência vossk acabou de perder um agente muito caro. Aqui está seu pagamento. Nunca nos vimos.",
          "Восская разведка только что лишилась очень дорогого агента. Вот твой гонорар. Мы не встречались.",
          "沃斯克情报部刚损失了一名非常昂贵的特工。这是你的酬劳。我们从没见过。")

ST = "{st}"
TR = [("Trader Alpha", (-60000, 3000, 90000), "station -60000 3000 90000 / station -20000 6000 140000 / station -70000 0 170000"),
      ("Trader Beta", (40000, -4000, 110000), "station 40000 -4000 110000 / station 80000 0 160000 / station 30000 -6000 190000"),
      ("Trader Gamma", (-40000, 9000, 260000), "station -40000 9000 260000 / station 10000 12000 300000 / station -50000 6000 330000"),
      ("Trader Delta", (70000, 2000, 280000), "station 70000 2000 280000 / station 110000 -2000 330000 / station 60000 4000 360000")]
JUMP = (180000, 20000, 420000)

steps = [
    setv("st", "missionstation"),
    {"type": "random", "branches": [{"weight": 1, "steps": [setv("spy", i + 1)]} for i in range(4)]},
    dialog((COR, d1), (COR, d2)),
    {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
    {"type": "questorbit", "station": ST},
    {"type": "note", "text": "Four named freighters loop in the mission's orbit; 'spy' (1-4, random) is the one whose lock (scanned()) unmasks the Vossk agent."},
]
for name, at, route in TR:
    steps += [
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 1, "race": "terran", "behaviour": "friendly", "name": name,
         "at": " ".join(map(str, at)), "hull": 3},
    ]
steps += [{"type": "wait", "seconds": 3}]
for name, at, route in TR:
    steps += [{"type": "shiproute", "ship": name, "route": route, "loop": True, "speed": 0.6, "fight": False}]
steps += [
    setv("hunt", 1),
    {"type": "objective", "text": o_scan, "station": ST},
    iff("players >= 2", [radio(COR, r_r1, "@a[role=1]"), radio(COR, r_r2, "@a[role=2]")]),
]
checks = []
for i, (name, at, route) in enumerate(TR, start=1):
    checks += [
        iff(f"found == 0 and spy == {i} and scanned({name}) > 0", [setv("found", i)]),
        iff(f"found == 0 and spy != {i} and seen{i} == 0 and scanned({name}) > 0",
            [setv(f"seen{i}", 1), radio(COR, r_clean), {"type": "points", "who": "@a[role=1]", "amount": 1}]),
        iff(f"hunt == 1 and found == 0 and spy == {i} and alive({name}) == 0", [setv("hunt", 0), {"type": "fail", "title": f_lost}]),
        iff(f"hunt == 1 and spy != {i} and alive({name}) == 0", [setv("hunt", 0), {"type": "fail", "title": f_shot}]),
    ]
steps += [
    {"type": "every", "seconds": 1, "steps": checks},
    {"type": "waituntil", "condition": "found > 0"},
    setv("hunt", 2),
    {"type": "checkpoint", "name": "unmasked"},
    {"type": "sound", "sound": "success"},
    radio(COR, r_found),
]
for i, (name, at, route) in enumerate(TR, start=1):
    x, y, z = at
    steps += [iff(f"found == {i}", [
        {"type": "shipaction", "ship": name, "action": "jump"},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 63, "count": 1, "race": "vossk", "behaviour": "enemy", "name": "Whisper",
         "at": f"{x} {y + 3000} {z + 6000}", "hull": "2.5 + 0.75 * (players - 1)", "guns": 1.2},
        {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 9, "count": "1 + floor(players / 2)", "race": "vossk", "behaviour": "enemy",
         "name": "Whisper Escort", "at": f"{x + 12000} {y} {z + 12000}"},
    ])]
steps += [
    {"type": "wait", "seconds": 3},
    {"type": "music", "track": "battle"},
    radio(WHI, v_whisper),
    {"type": "shipgoto", "ship": "Whisper", "to": "station " + " ".join(map(str, JUMP)), "speed": 1.1, "radius": 3000},
    {"type": "waypoint", "station": ST, "at": " ".join(map(str, JUMP))},
    {"type": "objective", "text": o_kill, "station": ST},
    {"type": "every", "seconds": 1, "steps": [
        iff(f"hunt == 2 and alive(Whisper) > 0 and {near('Whisper', *JUMP, 5000)}", [setv("hunt", 0), {"type": "fail", "title": f_escaped}])]},
    {"type": "waituntil", "condition": "alive(Whisper) == 0"},
    setv("hunt", 0),
    {"type": "waypoint", "station": ST, "at": ""},
    radio(COR, r_win),
    {"type": "points", "who": "@alive[orbit={st}]", "amount": 2},
    {"type": "questorbit", "station": ST, "on": False},
    {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
    dialog((COR, d_end)),
    {"type": "standing", "race": "terran", "amount": 5},
    {"type": "standing", "race": "vossk", "amount": -5},
    {"type": "complete"},
]
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": COR, "offer": offer,
    "stations": [70, 71, 72, 73, 74, 75, 76, 77, 78, 79],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 70000, "startsWhen": "rank >= 4",
    "variables": [{"name": n, "value": 0} for n in ["st", "spy", "found", "hunt", "seen1", "seen2", "seen3", "seen4"]],
    "steps": steps,
}
write("silent_hunter", mission, sys.argv[1])
