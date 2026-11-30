# Writes Resources/GoF2Base/events/pilgrim_fleet.gof2mission.bytes: python -I pilgrim_fleet.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

ELD = "nivelian male Elder Sau-Remi"

title = L("Pilgrim Fleet", "أسطول الحجاج", "Pilgerflotte", "Flota de peregrinos", "Flotte de pèlerins", "तीर्थयात्रियों का बेड़ा", "Flotta dei pellegrini",
          "巡礼船団", "순례 선단", "Pelgrimsvloot", "Flota pielgrzymów", "Frota de peregrinos", "Флот паломников", "朝圣船队")
offer = L(
    "Five pilgrim ships cross this orbit to the old shrine beacon every year. This year the Void came back to the same stretch of space. They're slow, they're unarmed, and they won't turn back. Fly with them. Every ship you bring through is paid for.",
    "خمس سفن حجاج تعبر هذا المدار إلى منارة المزار القديمة كل عام. هذا العام عاد الفراغ إلى البقعة نفسها من الفضاء. إنها بطيئة وغير مسلحة ولن تعود أدراجها. طِر معها. كل سفينة تعبر بها لها أجرها.",
    "Jedes Jahr überqueren fünf Pilgerschiffe diesen Orbit zum alten Schreinfeuer. Dieses Jahr ist die Leere in denselben Raum zurückgekehrt. Sie sind langsam, unbewaffnet und kehren nicht um. Flieg mit ihnen. Jedes Schiff, das du durchbringst, wird bezahlt.",
    "Cada año cinco naves de peregrinos cruzan esta órbita hacia la vieja baliza del santuario. Este año el Vacío ha vuelto al mismo tramo de espacio. Son lentas, van desarmadas y no darán la vuelta. Vuela con ellas. Se paga cada nave que lleves al otro lado.",
    "Chaque année, cinq vaisseaux de pèlerins traversent cette orbite jusqu'à la vieille balise du sanctuaire. Cette année, le Vide est revenu dans le même coin d'espace. Ils sont lents, désarmés et ne feront pas demi-tour. Vole avec eux. Chaque vaisseau que tu fais passer est payé.",
    "हर साल पाँच तीर्थयात्री जहाज़ इस कक्षा को पार कर पुराने तीर्थ-दीप तक जाते हैं। इस साल शून्य उसी इलाक़े में लौट आया है। वे धीमे हैं, निहत्थे हैं, और पीछे नहीं मुड़ेंगे। उनके साथ उड़ो। जिस भी जहाज़ को पार कराओगे, उसका भुगतान मिलेगा।",
    "Ogni anno cinque navi di pellegrini attraversano quest'orbita fino al vecchio faro del santuario. Quest'anno il Vuoto è tornato nello stesso tratto di spazio. Sono lente, disarmate e non torneranno indietro. Vola con loro. Ogni nave che porti dall'altra parte è pagata.",
    "毎年、五隻の巡礼船がこの軌道を越えて古い聖堂のビーコンへ向かう。今年は虚無が同じ宙域に戻ってきた。遅く、武装もなく、引き返しもしない。共に飛んでくれ。通り抜けさせた船一隻ごとに報酬を払う。",
    "매년 순례선 다섯 척이 이 궤도를 건너 옛 성소 신호기로 간다. 올해는 공허가 같은 공간으로 돌아왔다. 느리고, 무장도 없고, 돌아서지도 않을 것이다. 함께 날아다오. 건너게 해준 배마다 값을 치르겠다.",
    "Elk jaar steken vijf pelgrimsschepen deze baan over naar het oude heiligdombaken. Dit jaar is de Leegte teruggekomen naar hetzelfde stuk ruimte. Ze zijn traag, ongewapend en keren niet om. Vlieg met ze mee. Elk schip dat je erdoor brengt wordt betaald.",
    "Co roku pięć statków pielgrzymów przecina tę orbitę w drodze do starej latarni sanktuarium. W tym roku Pustka wróciła w ten sam rejon. Są wolne, nieuzbrojone i nie zawrócą. Leć z nimi. Za każdy statek, który przeprowadzisz, jest zapłata.",
    "Todo ano cinco naves de peregrinos cruzam esta órbita até o velho farol do santuário. Este ano o Vazio voltou ao mesmo trecho do espaço. São lentas, desarmadas e não vão voltar atrás. Voe com elas. Cada nave que você fizer passar será paga.",
    "Каждый год пять кораблей паломников пересекают эту орбиту к старому маяку святилища. В этом году Пустота вернулась в тот же участок космоса. Они медленные, безоружные и не повернут назад. Лети с ними. За каждый проведённый корабль заплатят.",
    "每年都有五艘朝圣船穿过这条轨道前往古老的圣坛信标。今年虚空又回到了同一片空域。它们很慢，没有武装，也不会回头。和它们一起飞。每护送过去一艘都有报酬。")
d1 = L("The pilgrims will not fire a shot, not even to save themselves. That is their faith. Yours, I hope, is in your guns.",
       "الحجاج لن يطلقوا رصاصة واحدة، ولا حتى لينقذوا أنفسهم. هذا إيمانهم. وإيمانك، كما آمل، في مدافعك.",
       "Die Pilger werden keinen Schuss abgeben, nicht einmal, um sich zu retten. Das ist ihr Glaube. Deiner, hoffe ich, liegt in deinen Geschützen.",
       "Los peregrinos no dispararán ni una vez, ni siquiera para salvarse. Esa es su fe. La tuya, espero, está en tus cañones.",
       "Les pèlerins ne tireront pas un coup, même pas pour se sauver. C'est leur foi. La tienne, j'espère, est dans tes canons.",
       "तीर्थयात्री एक भी गोली नहीं चलाएँगे, ख़ुद को बचाने के लिए भी नहीं। यही उनकी आस्था है। तुम्हारी, उम्मीद है, तुम्हारी तोपों में है।",
       "I pellegrini non spareranno un colpo, nemmeno per salvarsi. È la loro fede. La tua, spero, è nei tuoi cannoni.",
       "巡礼者は一発も撃たない。己を救うためでさえも。それが彼らの信仰だ。あなたの信仰は、願わくば砲にあらんことを。",
       "순례자들은 한 발도 쏘지 않는다. 스스로를 구하기 위해서도. 그것이 그들의 믿음이다. 그대의 믿음은 부디 그대의 포에 있기를.",
       "De pelgrims zullen geen schot lossen, zelfs niet om zichzelf te redden. Dat is hun geloof. Het jouwe, hoop ik, zit in je geschut.",
       "Pielgrzymi nie oddadzą ani jednego strzału, nawet by się ratować. Taka jest ich wiara. Twoja, mam nadzieję, jest w twoich działach.",
       "Os peregrinos não vão disparar um tiro, nem para se salvar. Essa é a fé deles. A sua, espero, está nos seus canhões.",
       "Паломники не сделают ни выстрела, даже ради спасения. Такова их вера. Твоя, надеюсь, — в твоих орудиях.",
       "朝圣者一枪也不会开，哪怕是为了自救。那是他们的信仰。你的信仰，但愿在你的炮上。")
o_launch = L("Launch and join the pilgrim fleet", "انطلق وانضم إلى أسطول الحجاج", "Starte und schließ dich der Pilgerflotte an", "Despega y únete a la flota de peregrinos",
             "Décolle et rejoins la flotte de pèlerins", "उड़ान भरो और तीर्थयात्री बेड़े से जुड़ो", "Decolla e unisciti alla flotta dei pellegrini", "発進して巡礼船団に加われ",
             "출격해서 순례 선단에 합류하라", "Vertrek en sluit je aan bij de pelgrimsvloot", "Wystartuj i dołącz do floty pielgrzymów", "Decole e junte-se à frota de peregrinos",
             "Взлетай и присоединяйся к флоту паломников", "起飞加入朝圣船队")
o_escort = L("Escort the pilgrims to the shrine beacon ({left} left)", "رافق الحجاج إلى منارة المزار (بقي {left})", "Geleite die Pilger zum Schreinfeuer (noch {left})",
             "Escolta a los peregrinos hasta la baliza del santuario (quedan {left})", "Escorte les pèlerins jusqu'à la balise du sanctuaire ({left} restants)",
             "तीर्थयात्रियों को तीर्थ-दीप तक ले जाओ ({left} बचे)", "Scorta i pellegrini al faro del santuario (ne restano {left})", "巡礼者を聖堂のビーコンまで護衛せよ（残り{left}）",
             "순례자들을 성소 신호기까지 호위하라 (남은 수 {left})", "Escorteer de pelgrims naar het heiligdombaken (nog {left})", "Eskortuj pielgrzymów do latarni sanktuarium (zostało {left})",
             "Escolte os peregrinos até o farol do santuário (restam {left})", "Доведи паломников до маяка святилища (осталось {left})", "护送朝圣者到圣坛信标（剩余{left}）")
r_role1 = L("Stay among the pilgrims. If the Void reaches them, it reaches you first.", "ابقَ بين الحجاج. إن وصلهم الفراغ فليصل إليك أولًا.",
            "Bleib zwischen den Pilgern. Wenn die Leere sie erreicht, dann erst dich.", "Quédate entre los peregrinos. Si el Vacío los alcanza, que te alcance a ti primero.",
            "Reste parmi les pèlerins. Si le Vide les atteint, qu'il t'atteigne d'abord.", "तीर्थयात्रियों के बीच रहो। शून्य उन तक पहुँचे, तो पहले तुम तक पहुँचे।",
            "Resta tra i pellegrini. Se il Vuoto li raggiunge, che raggiunga prima te.", "巡礼者の中にいてくれ。虚無が彼らに届くなら、まずあなたに届くように。",
            "순례자들 사이에 머물러라. 공허가 그들에게 닿는다면, 먼저 그대에게 닿게 하라.", "Blijf tussen de pelgrims. Als de Leegte ze bereikt, dan eerst jou.",
            "Zostań między pielgrzymami. Jeśli Pustka do nich dotrze, niech najpierw dotrze do ciebie.", "Fique entre os peregrinos. Se o Vazio os alcançar, que alcance você primeiro.",
            "Держись среди паломников. Если Пустота доберётся до них, пусть сначала доберётся до тебя.", "待在朝圣者中间。虚空要碰他们，先得碰你。")
r_role2 = L("The rest of you, range ahead. The Void comes from the dark side of the orbit.", "أما البقية فاستطلعوا في المقدمة. الفراغ يأتي من الجانب المظلم من المدار.",
            "Der Rest fliegt voraus. Die Leere kommt von der dunklen Seite des Orbits.", "Los demás, adelantaos. El Vacío viene del lado oscuro de la órbita.",
            "Les autres, partez en éclaireurs. Le Vide vient du côté sombre de l'orbite.", "बाकी सब आगे टोह लो। शून्य कक्षा के अँधेरे हिस्से से आता है।",
            "Voi altri, andate in avanscoperta. Il Vuoto arriva dal lato buio dell'orbita.", "残りは先行してくれ。虚無は軌道の暗い側から来る。",
            "나머지는 앞서 정찰하라. 공허는 궤도의 어두운 쪽에서 온다.", "De rest gaat vooruit op verkenning. De Leegte komt van de donkere kant van de baan.",
            "Reszta leci przodem. Pustka nadchodzi od ciemnej strony orbity.", "O resto, vá à frente. O Vazio vem do lado escuro da órbita.",
            "Остальные — вперёд, в разведку. Пустота приходит с тёмной стороны орбиты.", "其余人到前方去。虚空从轨道的暗面来。")
r_void = L("They are here. May the light keep us.", "إنهم هنا. ليحفظنا النور.", "Sie sind hier. Möge das Licht uns bewahren.", "Están aquí. Que la luz nos guarde.",
           "Ils sont là. Que la lumière nous garde.", "वे आ गए। प्रकाश हमारी रक्षा करे।", "Sono qui. Che la luce ci protegga.", "来た。光よ、我らを守りたまえ。",
           "그들이 왔다. 빛이 우리를 지켜주기를.", "Ze zijn er. Moge het licht ons bewaren.", "Są tutaj. Niech światło nas strzeże.", "Eles chegaram. Que a luz nos guarde.",
           "Они здесь. Да хранит нас свет.", "它们来了。愿光明守护我们。")
r_lost = L("We lost a pilgrim ship. Keep going. They would want us to keep going.", "فقدنا سفينة حجاج. واصلوا. كانوا سيريدون أن نواصل.",
           "Wir haben ein Pilgerschiff verloren. Weiter. Sie hätten gewollt, dass wir weitermachen.", "Hemos perdido una nave de peregrinos. Seguid. Ellos querrían que siguiéramos.",
           "Nous avons perdu un vaisseau de pèlerins. Continuez. Ils voudraient que nous continuions.", "हमने एक तीर्थयात्री जहाज़ खो दिया। आगे बढ़ते रहो। वे यही चाहते।",
           "Abbiamo perso una nave di pellegrini. Andate avanti. Avrebbero voluto così.", "巡礼船を一隻失った。進み続けよ。彼らもそれを望むだろう。",
           "순례선 한 척을 잃었다. 계속 가라. 그들도 그걸 원할 것이다.", "We zijn een pelgrimsschip kwijt. Ga door. Dat zouden ze gewild hebben.",
           "Straciliśmy statek pielgrzymów. Lećcie dalej. Oni by tego chcieli.", "Perdemos uma nave de peregrinos. Continuem. Eles iam querer que continuássemos.",
           "Мы потеряли корабль паломников. Не останавливайтесь. Они бы этого хотели.", "我们失去了一艘朝圣船。继续前进。他们也会希望我们继续。")
f_all = L("Every pilgrim ship was lost.", "فُقدت كل سفن الحجاج.", "Alle Pilgerschiffe sind verloren.", "Se perdieron todas las naves de peregrinos.", "Tous les vaisseaux de pèlerins sont perdus.",
          "सभी तीर्थयात्री जहाज़ खो गए।", "Tutte le navi dei pellegrini sono andate perdute.", "巡礼船はすべて失われた。", "순례선을 모두 잃었다.", "Alle pelgrimsschepen zijn verloren.",
          "Wszystkie statki pielgrzymów przepadły.", "Todas as naves de peregrinos se perderam.", "Все корабли паломников потеряны.", "所有朝圣船都没了。")
r_arrive = L("The beacon. We made it. The pilgrims will light their candles tonight, and one will be for you.", "المنارة. وصلنا. سيشعل الحجاج شموعهم الليلة، وواحدة ستكون لك.",
             "Das Feuer. Wir haben es geschafft. Die Pilger zünden heute Nacht ihre Kerzen an, und eine wird für dich sein.", "La baliza. Lo logramos. Esta noche los peregrinos encenderán sus velas, y una será por ti.",
             "La balise. Nous y sommes. Les pèlerins allumeront leurs bougies ce soir, et l'une sera pour toi.", "दीप आ गया। हम पहुँच गए। आज रात तीर्थयात्री दीये जलाएँगे, और एक तुम्हारे लिए होगा।",
             "Il faro. Ce l'abbiamo fatta. Stanotte i pellegrini accenderanno le loro candele, e una sarà per te.", "ビーコンだ。たどり着いた。今宵、巡礼者は蝋燭を灯す。その一本はあなたのためだ。",
             "신호기다. 해냈다. 오늘 밤 순례자들이 촛불을 밝힐 것이고, 그중 하나는 그대를 위한 것이다.", "Het baken. We zijn er. De pelgrims steken vannacht hun kaarsen aan, en één is voor jou.",
             "Latarnia. Udało się. Dziś w nocy pielgrzymi zapalą świece, a jedna będzie dla ciebie.", "O farol. Conseguimos. Esta noite os peregrinos acenderão suas velas, e uma será por você.",
             "Маяк. Мы дошли. Сегодня ночью паломники зажгут свечи, и одна будет за тебя.", "信标到了。我们做到了。今晚朝圣者会点起蜡烛，其中一支是为你点的。")
t_saved = L("For every pilgrim ship brought through", "عن كل سفينة حجاج عبرت", "Für jedes durchgebrachte Pilgerschiff", "Por cada nave de peregrinos que llegó",
            "Pour chaque vaisseau de pèlerins qui est passé", "हर पार कराए गए तीर्थयात्री जहाज़ के लिए", "Per ogni nave di pellegrini portata dall'altra parte",
            "通り抜けた巡礼船ごとに", "건너온 순례선마다", "Voor elk pelgrimsschip dat erdoor kwam", "Za każdy przeprowadzony statek pielgrzymów",
            "Por cada nave de peregrinos que passou", "За каждый проведённый корабль паломников", "每艘护送过去的朝圣船")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")
d_end = L("The shrine keepers send their thanks, and something more useful: credits. Fly in peace, pilot.", "حراس المزار يرسلون شكرهم، وشيئًا أنفع: الرصيد. طِر بسلام أيها الطيار.",
          "Die Hüter des Schreins schicken ihren Dank und etwas Nützlicheres: Credits. Flieg in Frieden, Pilot.", "Los guardianes del santuario envían su agradecimiento, y algo más útil: créditos. Vuela en paz, piloto.",
          "Les gardiens du sanctuaire t'envoient leurs remerciements, et quelque chose de plus utile : des crédits. Vole en paix, pilote.", "तीर्थ के रखवाले धन्यवाद भेजते हैं, और कुछ ज़्यादा काम की चीज़: क्रेडिट। शांति से उड़ो, पायलट।",
          "I custodi del santuario mandano i loro ringraziamenti, e qualcosa di più utile: crediti. Vola in pace, pilota.", "聖堂の守り手から感謝と、もっと役に立つもの、クレジットが届いている。安らかに飛べ、パイロット。",
          "성소 수호자들이 감사와 함께 더 쓸모 있는 것, 크레딧을 보냈다. 평안히 날아라, 파일럿.", "De hoeders van het heiligdom sturen hun dank, en iets nuttigers: credits. Vlieg in vrede, piloot.",
          "Strażnicy sanktuarium przesyłają podziękowania i coś bardziej przydatnego: kredyty. Leć w pokoju, pilocie.", "Os guardiões do santuário mandam agradecimentos, e algo mais útil: créditos. Voe em paz, piloto.",
          "Хранители святилища шлют благодарность и кое-что полезнее: кредиты. Лети с миром, пилот.", "圣坛的守护者送来谢意，还有更实用的东西：信用点。平安飞行，飞行员。")

ST = "{st}"
END = (110000, 15000, 330000)
void_wave = lambda count, at: {"type": "spawn", "who": "@r[orbit={st}]", "ship": 8, "count": count, "race": "void", "behaviour": "enemy", "name": "Void Hunter", "at": at}
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": ELD, "offer": offer,
    "stations": [20, 21, 23, 24, 55, 56, 57],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 50000, "startsWhen": "rank >= 4",
    "variables": [{"name": n, "value": v} for n, v in [("st", 0), ("escort", 0), ("left", 5), ("saved", 0)]],
    "steps": [
        setv("st", "missionstation"),
        dialog((ELD, d1)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Five slow pilgrim ships to the shrine beacon; three Void attacks on the way (the last from ahead); paid 12 000 per ship that arrives."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 20, "count": 5, "race": "nivelian", "behaviour": "friendly", "name": "Pilgrim",
         "at": "-10000 0 40000", "hull": "1.5 + 0.4 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        setv("escort", 1),
        {"type": "shiproute", "ship": "Pilgrim", "route": "station -10000 0 40000 / station 30000 5000 150000 / station 70000 10000 240000 / station " + " ".join(map(str, END)),
         "speed": 0.8, "then": "hold"},
        {"type": "waypoint", "station": ST, "at": " ".join(map(str, END))},
        {"type": "objective", "text": o_escort, "station": ST},
        iff("players >= 2", [radio(ELD, r_role1, "@a[role=1]"), radio(ELD, r_role2, "@a[role=!1]")]),
        {"type": "every", "seconds": 2, "steps": [
            iff("escort == 1 and alive(Pilgrim) < left", [
                setv("left", "alive(Pilgrim)"),
                iff("left > 0", [radio(ELD, r_lost), {"type": "objective", "text": o_escort, "station": ST}]),
            ]),
            iff("escort == 1 and alive(Pilgrim) == 0", [setv("escort", 0), {"type": "fail", "title": f_all}]),
        ]},
        {"type": "parallel", "steps": [
            {"type": "wait", "seconds": 25},
            radio(ELD, r_void),
            {"type": "music", "track": "battle"},
            void_wave("1 + floor(players / 2)", "-60000 -20000 120000"),
            {"type": "wait", "seconds": 45},
            void_wave("2 + floor(players / 2)", "120000 25000 170000"),
            {"type": "wait", "seconds": 45},
            void_wave("2 + floor(players / 2)", "150000 20000 380000"),
            {"type": "wait", "seconds": 3},
            {"type": "shipattack", "ship": "Void Hunter", "target": "ship Pilgrim"},
        ]},
        {"type": "waituntil", "condition": near("Pilgrim", *END, 6000)},
        setv("saved", "alive(Pilgrim)"),
        setv("escort", 0),
        iff("saved >= 5", [{"type": "points", "who": "@a[role=1]", "amount": 3}]),
        radio(ELD, r_arrive),
        {"type": "reward", "credits": "saved * 12000", "title": t_saved},
        {"type": "shipaction", "ship": "Pilgrim", "action": "jump"},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        dialog((ELD, d_end)),
        {"type": "standing", "race": "nivelian", "amount": "saved * 2"},
        {"type": "complete"},
    ],
}
write("pilgrim_fleet", mission, sys.argv[1])
