# Writes Resources/GoF2Base/events/the_twins.gof2mission.bytes: python -I the_twins.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

HAL = "midorian male Bounty Clerk Halo"
CAS = "pirate male Castor"
POL = "pirate male Pollux"

title = L("The Twins", "التوأمان", "Die Zwillinge", "Los gemelos", "Les jumeaux", "जुड़वाँ", "I gemelli", "双子", "쌍둥이", "De tweeling", "Bliźniacy", "Os gêmeos",
          "Близнецы", "双子")
offer = L(
    "Castor and Pollux, twin pirate aces, are working this orbit from opposite ends. Kill one and the other bolts for the jump point. Kill them together, within half a minute of each other, and the guild pays a bonus. Two pilots make it easy. One makes it a story.",
    "كاستور وبولوكس، توأمان من أمهر القراصنة، يعملان في هذا المدار من طرفين متقابلين. اقتل أحدهما فيندفع الآخر نحو نقطة القفز. اقتلهما معًا، في غضون نصف دقيقة، وتدفع النقابة مكافأة. طياران يجعلان الأمر سهلًا. طيار واحد يجعله حكاية.",
    "Castor und Pollux, Zwillings-Piratenasse, arbeiten diesen Orbit von entgegengesetzten Enden. Töte einen, und der andere flieht zum Sprungpunkt. Töte beide zusammen, innerhalb einer halben Minute, und die Gilde zahlt einen Bonus. Zwei Piloten machen es leicht. Einer macht eine Geschichte daraus.",
    "Cástor y Pólux, ases piratas gemelos, trabajan esta órbita desde extremos opuestos. Mata a uno y el otro huirá al punto de salto. Mátalos juntos, con menos de medio minuto de diferencia, y el gremio paga una prima. Dos pilotos lo hacen fácil. Uno lo convierte en una leyenda.",
    "Castor et Pollux, as pirates jumeaux, écument cette orbite depuis ses deux extrémités. Tue l'un et l'autre file vers le point de saut. Tue-les ensemble, à moins d'une demi-minute d'écart, et la guilde paie une prime. Deux pilotes, c'est facile. Un seul, c'est une légende.",
    "कैस्टर और पोलक्स, जुड़वाँ डाकू इक्के, इस कक्षा में दो उलटे छोरों से काम करते हैं। एक को मारो तो दूसरा जंप पॉइंट की ओर भागेगा। दोनों को साथ मारो, आधे मिनट के भीतर, तो गिल्ड बोनस देगा। दो पायलट हों तो आसान है। एक हो तो क़िस्सा बन जाता है।",
    "Castore e Polluce, assi pirati gemelli, battono quest'orbita da estremità opposte. Uccidine uno e l'altro scappa verso il punto di salto. Uccidili insieme, entro mezzo minuto, e la gilda paga un premio. Due piloti lo rendono facile. Uno solo ne fa una leggenda.",
    "双子の海賊エース、カストルとポルックスがこの軌道の両端で稼いでいる。片方を殺せばもう片方はジャンプポイントへ逃げる。半分以内に二人とも仕留めればギルドがボーナスを払う。二人なら簡単だ。一人なら語り草になる。",
    "쌍둥이 해적 에이스 카스토르와 폴룩스가 이 궤도 양 끝에서 활동한다. 하나를 죽이면 다른 하나는 점프 지점으로 튄다. 30초 안에 둘 다 잡으면 길드가 보너스를 준다. 둘이면 쉽다. 혼자면 전설이 된다.",
    "Castor en Pollux, piratenazen en tweeling, werken deze baan vanaf tegenovergestelde kanten. Dood er één en de ander vlucht naar het sprongpunt. Dood ze samen, binnen een halve minuut van elkaar, en het gilde betaalt een bonus. Met twee piloten is het makkelijk. Met één wordt het een verhaal.",
    "Kastor i Polluks, bliźniacy, pirackie asy, działają na tej orbicie z przeciwnych krańców. Zabij jednego, a drugi rzuci się do punktu skoku. Zabij ich razem, w ciągu pół minuty, a gildia zapłaci premię. Dwóch pilotów – łatwizna. Jeden – legenda.",
    "Castor e Pólux, ases piratas gêmeos, atuam nesta órbita de pontas opostas. Mate um e o outro foge para o ponto de salto. Mate os dois juntos, com menos de meio minuto de diferença, e a guilda paga um bônus. Dois pilotos tornam fácil. Um só vira lenda.",
    "Кастор и Поллукс, близнецы, пиратские асы, работают на этой орбите с противоположных концов. Убей одного — другой рванёт к точке прыжка. Убей обоих вместе, в пределах полуминуты, и гильдия доплатит. С двумя пилотами — легко. С одним — легенда.",
    "卡斯托尔和波吕克斯，一对双胞胎海盗王牌，分别在这条轨道的两端活动。杀掉一个，另一个就会冲向跃迁点。半分钟之内两个一起解决，公会会付奖金。两名飞行员很轻松。一个人，那就是传奇。")
o_launch = L("Launch and find the twins", "انطلق وابحث عن التوأمين", "Starte und finde die Zwillinge", "Despega y encuentra a los gemelos", "Décolle et trouve les jumeaux",
             "उड़ान भरो और जुड़वाँ ढूँढो", "Decolla e trova i gemelli", "発進して双子を探せ", "출격해서 쌍둥이를 찾아라", "Vertrek en vind de tweeling",
             "Wystartuj i znajdź bliźniaków", "Decole e encontre os gêmeos", "Взлетай и найди близнецов", "起飞寻找双子")
o_kill = L("Destroy Castor and Pollux, within 30 seconds of each other", "دمّر كاستور وبولوكس، في غضون 30 ثانية من بعضهما", "Zerstöre Castor und Pollux, innerhalb von 30 Sekunden",
           "Destruye a Cástor y Pólux, con menos de 30 segundos de diferencia", "Détruis Castor et Pollux, à moins de 30 secondes d'écart",
           "कैस्टर और पोलक्स को 30 सेकंड के भीतर नष्ट करो", "Distruggi Castore e Polluce, entro 30 secondi l'uno dall'altro", "カストルとポルックスを30秒以内に両方撃破せよ",
           "카스토르와 폴룩스를 30초 이내에 둘 다 파괴하라", "Vernietig Castor en Pollux, binnen 30 seconden van elkaar", "Zniszcz Kastora i Polluksa w odstępie do 30 sekund",
           "Destrua Castor e Pólux, com menos de 30 segundos de diferença", "Уничтожь Кастора и Поллукса с разницей не больше 30 секунд", "在30秒内先后击毁卡斯托尔和波吕克斯")
r_r1 = L("Castor is yours, at the near end.", "كاستور لك، عند الطرف القريب.", "Castor gehört dir, am nahen Ende.", "Cástor es tuyo, en el extremo cercano.",
         "Castor est pour toi, du côté proche.", "कैस्टर तुम्हारा है, पास वाले छोर पर।", "Castore è tuo, all'estremità vicina.", "カストルはお前の担当だ。手前側にいる。",
         "카스토르는 네 담당이다. 가까운 쪽에 있다.", "Castor is van jou, aan de dichtbije kant.", "Kastor jest twój, od bliższej strony.", "Castor é seu, na ponta mais próxima.",
         "Кастор — твой, на ближнем конце.", "卡斯托尔归你，在近端。")
r_r2 = L("Pollux is yours, out at the far end. Call it when you're on him.", "بولوكس لك، عند الطرف البعيد. أبلغ حين تصل إليه.",
         "Pollux gehört dir, draußen am fernen Ende. Sag Bescheid, wenn du an ihm dran bist.", "Pólux es tuyo, en el extremo lejano. Avisa cuando lo tengas.",
         "Pollux est pour toi, tout au bout. Préviens quand tu es sur lui.", "पोलक्स तुम्हारा है, दूर वाले छोर पर। उस तक पहुँचो तो बताना।",
         "Polluce è tuo, all'estremità lontana. Avvisa quando ce l'hai.", "ポルックスはお前の担当だ。奥の端にいる。食いついたら知らせろ。",
         "폴룩스는 네 담당이다. 먼 쪽 끝에 있다. 붙으면 알려라.", "Pollux is van jou, aan de verre kant. Meld het als je op hem zit.",
         "Polluks jest twój, na dalekim końcu. Daj znać, gdy go dorwiesz.", "Pólux é seu, na ponta distante. Avise quando estiver nele.",
         "Поллукс — твой, на дальнем конце. Скажи, когда сядешь ему на хвост.", "波吕克斯归你，在远端。咬住他就报告。")
c_taunt = L("Come on then, hunter. My brother will hear you coming.", "هيا إذن أيها الصياد. سيسمعك أخي قادمًا.", "Na komm schon, Jäger. Mein Bruder hört dich kommen.",
            "Vamos, cazador. Mi hermano te oirá llegar.", "Allez, chasseur. Mon frère t'entendra arriver.", "आओ फिर, शिकारी। मेरा भाई तुम्हारे आने की आहट सुन लेगा।",
            "Avanti, cacciatore. Mio fratello ti sentirà arrivare.", "来いよ、狩人。兄弟にはお前の足音が聞こえる。", "덤벼라, 사냥꾼. 내 형제가 네 소리를 들을 거다.",
            "Kom maar op, jager. Mijn broer hoort je aankomen.", "No dawaj, łowco. Mój brat usłyszy, że nadchodzisz.", "Vem, caçador. Meu irmão vai ouvir você chegando.",
            "Ну давай, охотник. Брат услышит, что ты идёшь.", "来啊，猎人。我兄弟会听见你来的。")
p_run = L("Brother? Brother! ... I'm out of here.", "أخي؟ أخي! ... أنا راحل.", "Bruder? Bruder! ... Ich bin weg.", "¿Hermano? ¡Hermano! ... Me largo.", "Frère ? Frère ! ... Je me tire.",
          "भाई? भाई! ... मैं चला।", "Fratello? Fratello! ... Io me ne vado.", "兄弟？兄弟！……ずらかるぜ。", "형제? 형제여! ... 난 간다.", "Broer? Broer! ... Ik ben weg.",
          "Bracie? Bracie! ... Spadam stąd.", "Irmão? Irmão! ... Estou fora.", "Брат? Брат! ... Я сваливаю.", "兄弟？兄弟！……我撤了。")
r_runs = L("The other twin is running for the jump point! Cut him off!", "التوأم الآخر يهرب نحو نقطة القفز! اقطع عليه الطريق!",
           "Der andere Zwilling flieht zum Sprungpunkt! Schneid ihm den Weg ab!", "¡El otro gemelo huye al punto de salto! ¡Córtale el paso!",
           "L'autre jumeau file vers le point de saut ! Coupe-lui la route !", "दूसरा जुड़वाँ जंप पॉइंट की ओर भाग रहा है! उसका रास्ता काटो!",
           "L'altro gemello scappa verso il punto di salto! Taglialo fuori!", "もう一人がジャンプポイントへ逃げる！先回りしろ！", "다른 쌍둥이가 점프 지점으로 도망친다! 막아라!",
           "De andere tweelingbroer vlucht naar het sprongpunt! Snijd hem af!", "Drugi bliźniak ucieka do punktu skoku! Odetnij go!", "O outro gêmeo está fugindo para o ponto de salto! Corte o caminho dele!",
           "Второй близнец бежит к точке прыжка! Перехвати его!", "另一个双子往跃迁点跑了！拦住他！")
f_escaped = L("One of the twins escaped.", "هرب أحد التوأمين.", "Einer der Zwillinge ist entkommen.", "Uno de los gemelos escapó.", "Un des jumeaux s'est échappé.",
              "जुड़वाँ में से एक बच निकला।", "Uno dei gemelli è fuggito.", "双子の一人に逃げられた。", "쌍둥이 중 하나가 달아났다.", "Een van de tweeling is ontsnapt.",
              "Jeden z bliźniaków uciekł.", "Um dos gêmeos escapou.", "Один из близнецов ушёл.", "双子之一逃走了。")
t_step = L("In step: both twins within 30 seconds", "بتزامن: التوأمان في غضون 30 ثانية", "Im Gleichschritt: beide Zwillinge in 30 Sekunden", "Al unísono: los dos gemelos en 30 segundos",
           "Au pas : les deux jumeaux en 30 secondes", "एक ताल में: दोनों जुड़वाँ 30 सेकंड में", "All'unisono: entrambi i gemelli in 30 secondi", "息ぴったり：30秒以内に双子を撃破",
           "합을 맞춰: 30초 안에 쌍둥이 둘 다", "In de maat: beide tweelingen binnen 30 seconden", "Równo: obaj bliźniacy w 30 sekund", "Em sincronia: os dois gêmeos em 30 segundos",
           "В унисон: оба близнеца за 30 секунд", "步调一致：30秒内击毁双子")
r_done = L("Both twins down. The guild will want to shake your hand. Probably both of your hands.", "سقط التوأمان. ستريد النقابة مصافحتك. على الأرجح بكلتا يديك.",
           "Beide Zwillinge erledigt. Die Gilde wird dir die Hand schütteln wollen. Wahrscheinlich beide Hände.", "Los dos gemelos abatidos. El gremio querrá estrecharte la mano. Probablemente las dos.",
           "Les deux jumeaux sont tombés. La guilde voudra te serrer la main. Sans doute les deux.", "दोनों जुड़वाँ ढेर। गिल्ड तुमसे हाथ मिलाना चाहेगा। शायद दोनों हाथ।",
           "Entrambi i gemelli abbattuti. La gilda vorrà stringerti la mano. Probabilmente tutte e due.", "双子は二人とも撃墜。ギルドが握手したがるだろう。たぶん両手でな。",
           "쌍둥이 둘 다 격추. 길드가 악수하자고 할 거다. 아마 두 손 다.", "Beide tweelingen neer. Het gilde wil je de hand schudden. Waarschijnlijk allebei.",
           "Obaj bliźniacy zestrzeleni. Gildia zechce uścisnąć ci dłoń. Pewnie obie.", "Os dois gêmeos abatidos. A guilda vai querer apertar sua mão. Provavelmente as duas.",
           "Оба близнеца сбиты. Гильдия захочет пожать тебе руку. Скорее всего обе.", "双子都被击落了。公会会想跟你握手。大概两只手都要握。")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")

ST = "{st}"
A, B, JUMP = (-60000, 5000, 70000), (90000, 20000, 360000), (200000, 40000, 200000)
xyz = lambda p: " ".join(map(str, p))
twin = lambda name, at: {"type": "spawn", "who": "@r[orbit={st}]", "ship": 34, "count": 1, "race": "pirate", "behaviour": "enemy", "name": name, "at": xyz(at),
                         "hull": "2.5 + 0.75 * (players - 1)", "guns": 1.3}
guard = lambda at: {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 2, "count": "1 + floor(players / 3)", "race": "pirate", "behaviour": "enemy", "name": "Twin Guard",
                    "at": f"{at[0] + 6000} {at[1]} {at[2] + 6000}"}


def run_for(name):
    return [setv("running", 1), radio(POL if name == "Pollux" else CAS, p_run), radio(HAL, r_runs),
            {"type": "shipgoto", "ship": name, "to": "station " + xyz(JUMP), "speed": 1.3, "radius": 3000},
            {"type": "waypoint", "station": ST, "at": xyz(JUMP)}]


mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": HAL, "offer": offer,
    "stations": [75, 76, 77, 79, 80, 82, 84, 85, 87, 89],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 55000, "startsWhen": "rank >= 5",
    "variables": [{"name": n, "value": 0} for n in ["st", "hunt", "dc", "dp", "tc", "tp", "running"]],
    "steps": [
        setv("st", "missionstation"),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Castor near, Pollux far; each dies once: tc / tp the time. One dead and 30 s gone with the other alive: the other runs for the jump point (fail there). Both within 30 s: bonus."},
        twin("Castor", A), twin("Pollux", B), guard(A), guard(B),
        {"type": "wait", "seconds": 3},
        {"type": "shipaction", "ship": "Castor", "action": "hold"},
        {"type": "shipaction", "ship": "Pollux", "action": "hold"},
        setv("hunt", 1),
        {"type": "objective", "text": o_kill, "station": ST},
        {"type": "waypoint", "station": ST, "at": xyz(A)},
        iff("players >= 2", [radio(HAL, r_r1, "@a[role=1]"), radio(HAL, r_r2, "@a[role=2]")]),
        radio(CAS, c_taunt),
        {"type": "music", "track": "battle"},
        {"type": "every", "seconds": 1, "steps": [
            iff("hunt == 1 and dc == 0 and alive(Castor) == 0", [setv("dc", 1), setv("tc", "time"), {"type": "waypoint", "station": ST, "at": xyz(B)}]),
            iff("hunt == 1 and dp == 0 and alive(Pollux) == 0", [setv("dp", 1), setv("tp", "time"), {"type": "waypoint", "station": ST, "at": xyz(A)}]),
            iff("hunt == 1 and running == 0 and dc == 1 and dp == 0 and time - tc > 30", run_for("Pollux")),
            iff("hunt == 1 and running == 0 and dp == 1 and dc == 0 and time - tp > 30", run_for("Castor")),
            iff(f"hunt == 1 and running == 1 and (({near('Castor', *JUMP, 5000)}) or ({near('Pollux', *JUMP, 5000)}))",
                [setv("hunt", 0), {"type": "fail", "title": f_escaped}]),
        ]},
        {"type": "waituntil", "condition": "dc == 1 and dp == 1"},
        setv("hunt", 0),
        {"type": "waypoint", "station": ST, "at": ""},
        iff("running == 0 and tp - tc <= 30 and tc - tp <= 30", [{"type": "reward", "credits": "30000", "title": t_step}, {"type": "points", "who": "@alive[orbit={st}]", "amount": 3}]),
        radio(HAL, r_done),
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        {"type": "standing", "race": "midorian", "amount": 5},
        {"type": "complete"},
    ],
}
write("the_twins", mission, sys.argv[1])
