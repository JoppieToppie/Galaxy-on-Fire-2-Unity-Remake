# Writes Resources/GoF2Base/events/the_hive.gof2mission.bytes: python -I the_hive.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

KOV = "terran female Major Kovac"

title = L("The Hive", "الخلية", "Der Schwarm", "La colmena", "La ruche", "छत्ता", "L'alveare", "巣", "벌집", "De korf", "Ul", "A colmeia", "Улей", "蜂巢")
offer = L(
    "A Vossk drone carrier slipped into this orbit and seeds it with fighters every half minute. The longer it lives, the more of them there are. Get to the carrier and break it. One pilot on the carrier and the rest on the swarm works best.",
    "حاملة طائرات فوسك مسيّرة تسللت إلى هذا المدار وتنثر فيه المقاتلات كل نصف دقيقة. كلما طال بقاؤها زاد عددها. اصل إلى الحاملة وحطّمها. أفضل طريقة: طيار على الحاملة والبقية على السرب.",
    "Ein Vossk-Drohnenträger hat sich in diesen Orbit geschlichen und setzt alle halbe Minute Jäger aus. Je länger er lebt, desto mehr werden es. Komm an den Träger heran und zerschlag ihn. Ein Pilot am Träger und der Rest am Schwarm klappt am besten.",
    "Un portadrones vossk se coló en esta órbita y la siembra de cazas cada medio minuto. Cuanto más viva, más habrá. Llega al portadrones y destrúyelo. Lo mejor: un piloto contra el portadrones y el resto contra el enjambre.",
    "Un porte-drones vossk s'est glissé sur cette orbite et y lâche des chasseurs toutes les trente secondes. Plus il vit, plus ils sont nombreux. Atteins le porteur et brise-le. Le mieux : un pilote sur le porteur, les autres sur l'essaim.",
    "एक वॉस्क ड्रोन वाहक इस कक्षा में घुस आया है और हर आधे मिनट में लड़ाकू छोड़ता है। वह जितना ज़्यादा जिएगा, वे उतने ज़्यादा होंगे। वाहक तक पहुँचो और उसे तोड़ दो। सबसे अच्छा: एक पायलट वाहक पर, बाकी झुंड पर।",
    "Una portadroni vossk si è infilata in quest'orbita e la semina di caccia ogni mezzo minuto. Più vive, più ce ne sono. Raggiungi la portadroni e spezzala. Funziona meglio con un pilota sulla portadroni e il resto sullo sciame.",
    "ヴォスクのドローン母艦がこの軌道に潜り込み、三十秒ごとに戦闘機をばらまいている。生かしておくほど数が増える。母艦にたどり着いて叩き割れ。一人が母艦、残りが群れを相手にするのが一番だ。",
    "보스크 드론 모함이 이 궤도에 숨어들어 30초마다 전투기를 뿌리고 있다. 오래 살려둘수록 수가 늘어난다. 모함에 접근해 박살 내라. 한 명은 모함, 나머지는 무리를 맡는 게 가장 좋다.",
    "Een Vossk-dronedrager is deze baan binnengeglipt en zaait er elke halve minuut jagers. Hoe langer hij leeft, hoe meer het er worden. Bereik de drager en breek hem. Eén piloot op de drager en de rest op de zwerm werkt het best.",
    "Lotniskowiec dronów Vossków wśliznął się na tę orbitę i co pół minuty wysiewa myśliwce. Im dłużej żyje, tym więcej ich jest. Dotrzyj do lotniskowca i rozbij go. Najlepiej: jeden pilot na lotniskowiec, reszta na rój.",
    "Um porta-drones vossk entrou nesta órbita e a semeia de caças a cada meio minuto. Quanto mais tempo vive, mais deles há. Chegue ao porta-drones e quebre-o. Funciona melhor com um piloto no porta-drones e o resto no enxame.",
    "Восский дронавианосец пробрался на эту орбиту и каждые полминуты высеивает истребители. Чем дольше он живёт, тем их больше. Доберись до носителя и разбей его. Лучше всего: один пилот на носителе, остальные на рое.",
    "一艘沃斯克无人机母舰溜进了这条轨道，每半分钟就撒出一批战机。它活得越久，战机就越多。冲到母舰跟前把它打碎。最好一人打母舰，其余人对付机群。")
d1 = L("The carrier hides at the far edge of the orbit behind its own swarm. Every drone you leave alive is one more on your tail.",
       "الحاملة تختبئ عند الحافة البعيدة من المدار خلف سربها. كل طائرة مسيّرة تتركها حية هي واحدة أخرى خلفك.",
       "Der Träger versteckt sich am fernen Rand des Orbits hinter seinem eigenen Schwarm. Jede Drohne, die du leben lässt, sitzt dir später im Nacken.",
       "El portadrones se esconde en el borde lejano de la órbita tras su propio enjambre. Cada dron que dejes vivo es uno más a tu cola.",
       "Le porteur se cache au bord de l'orbite derrière son propre essaim. Chaque drone que tu laisses en vie, c'en est un de plus dans tes six heures.",
       "वाहक कक्षा के दूर किनारे पर अपने ही झुंड के पीछे छिपा है। जो भी ड्रोन ज़िंदा छोड़ोगे, वह तुम्हारे पीछे लगेगा।",
       "La portadroni si nasconde al margine lontano dell'orbita dietro il suo sciame. Ogni drone che lasci in vita è uno in più alle tue spalle.",
       "母艦は軌道の向こう端で、自分の群れの陰に隠れている。生かしておいたドローンは、そのまま背後の敵になる。",
       "모함은 궤도 먼 끝에서 자기 무리 뒤에 숨어 있다. 살려둔 드론 하나하나가 네 꽁무니에 붙는다.",
       "De drager verstopt zich aan de verre rand van de baan achter zijn eigen zwerm. Elke drone die je laat leven, zit straks achter je.",
       "Lotniskowiec chowa się na dalekim skraju orbity za własnym rojem. Każdy dron, którego zostawisz, to jeden więcej na twoim ogonie.",
       "O porta-drones se esconde na borda distante da órbita atrás do próprio enxame. Cada drone que você deixar vivo é mais um na sua cola.",
       "Носитель прячется у дальнего края орбиты за своим роем. Каждый оставленный в живых дрон — ещё один у тебя на хвосте.",
       "母舰躲在轨道远端、自己的机群后面。你放过的每架无人机，都会多一个咬你尾巴的。")
o_launch = L("Launch and find the drone carrier", "انطلق وابحث عن حاملة المسيّرات", "Starte und finde den Drohnenträger", "Despega y encuentra el portadrones",
             "Décolle et trouve le porte-drones", "उड़ान भरो और ड्रोन वाहक ढूँढो", "Decolla e trova la portadroni", "発進してドローン母艦を探せ", "출격해서 드론 모함을 찾아라",
             "Vertrek en vind de dronedrager", "Wystartuj i znajdź lotniskowiec dronów", "Decole e encontre o porta-drones", "Взлетай и найди дронавианосец", "起飞寻找无人机母舰")
o_kill = L("Destroy the Hive ({drones} drones launched)", "دمّر الخلية (أُطلقت {drones} مسيّرة)", "Zerstöre den Schwarmträger ({drones} Drohnen gestartet)",
           "Destruye la Colmena ({drones} drones lanzados)", "Détruis la Ruche ({drones} drones lancés)", "छत्ते को नष्ट करो ({drones} ड्रोन छोड़े गए)",
           "Distruggi l'Alveare ({drones} droni lanciati)", "巣を破壊せよ（ドローン{drones}機発進）", "벌집을 파괴하라 (드론 {drones}기 출격)",
           "Vernietig de Korf ({drones} drones gelanceerd)", "Zniszcz Ul (wypuszczono {drones} dronów)", "Destrua a Colmeia ({drones} drones lançados)",
           "Уничтожь Улей (запущено дронов: {drones})", "摧毁蜂巢（已放出{drones}架无人机）")
r_role1 = L("You go for the carrier. Don't stop for drones.", "أنت تتجه إلى الحاملة. لا تتوقف من أجل المسيّرات.", "Du gehst auf den Träger. Halt nicht für Drohnen an.",
            "Tú ve a por el portadrones. No te pares por los drones.", "Toi, tu fonces sur le porteur. Ne t'arrête pas pour les drones.", "तुम वाहक पर जाओ। ड्रोन के लिए मत रुकना।",
            "Tu punta alla portadroni. Non fermarti per i droni.", "お前は母艦へ行け。ドローンに構うな。", "너는 모함으로 가라. 드론 때문에 멈추지 마.",
            "Jij gaat op de drager af. Stop niet voor drones.", "Ty lecisz na lotniskowiec. Nie zatrzymuj się dla dronów.", "Você vai no porta-drones. Não pare por causa dos drones.",
            "Ты идёшь на носитель. На дронов не отвлекайся.", "你去打母舰。别为无人机停下。")
r_role2 = L("The rest of you, thin the swarm so the carrier run has a chance.", "أما البقية فقلّلوا السرب لتنجح الهجمة على الحاملة.",
            "Der Rest dünnt den Schwarm aus, damit der Angriff auf den Träger eine Chance hat.", "Los demás, aclarad el enjambre para que el ataque al portadrones tenga una oportunidad.",
            "Les autres, éclaircissez l'essaim pour que l'attaque du porteur ait une chance.", "बाकी सब झुंड को छाँटो ताकि वाहक पर हमले को मौक़ा मिले।",
            "Voi altri, sfoltite lo sciame perché l'attacco alla portadroni abbia una possibilità.", "残りは群れを削れ。母艦への突撃が通るようにな。",
            "나머지는 무리를 솎아내라. 모함 돌격이 통하도록.", "De rest dunt de zwerm uit zodat de aanval op de drager een kans heeft.",
            "Reszta przerzedza rój, żeby atak na lotniskowiec miał szansę.", "O resto, diminua o enxame para o ataque ao porta-drones ter uma chance.",
            "Остальные прореживают рой, чтобы у атаки на носитель был шанс.", "其余人削减机群，让打母舰的人有机会。")
r_launch = L("The Hive is launching again!", "الخلية تُطلق من جديد!", "Der Schwarmträger startet wieder!", "¡La Colmena vuelve a lanzar!", "La Ruche relance !",
             "छत्ता फिर से छोड़ रहा है!", "L'Alveare lancia di nuovo!", "巣がまた発艦させている！", "벌집이 또 출격시킨다!", "De Korf lanceert weer!", "Ul znowu wypuszcza!",
             "A Colmeia está lançando de novo!", "Улей снова выпускает!", "蜂巢又在放飞了！")
r_dead = L("The Hive is breaking up! Its drones are lost without it. Mop them up.", "الخلية تتفكك! مسيّراتها ضائعة من دونها. نظّفوا ما تبقى.",
           "Der Schwarmträger bricht auseinander! Ohne ihn sind seine Drohnen verloren. Räumt auf.", "¡La Colmena se rompe! Sin ella sus drones están perdidos. Limpiad.",
           "La Ruche se disloque ! Ses drones sont perdus sans elle. Nettoyez.", "छत्ता बिखर रहा है! उसके बिना ड्रोन भटक जाएँगे। सफ़ाई करो।",
           "L'Alveare si sta disintegrando! Senza di lei i droni sono persi. Ripulite.", "巣が崩れていく！母艦なしではドローンは迷子だ。掃除しろ。",
           "벌집이 부서진다! 모함이 없으면 드론은 길을 잃는다. 쓸어버려.", "De Korf breekt op! Zonder hem zijn de drones verloren. Ruim ze op.",
           "Ul się rozpada! Bez niego drony są zgubione. Posprzątajcie.", "A Colmeia está se desfazendo! Sem ela os drones estão perdidos. Limpem.",
           "Улей разваливается! Без него дроны потеряны. Добейте их.", "蜂巢在解体！没了它，无人机就成了无头苍蝇。清理掉。")
t_fast = L("A bonus for a quick kill", "مكافأة على القضاء السريع", "Ein Bonus für einen schnellen Abschuss", "Una prima por un derribo rápido", "Une prime pour une destruction rapide",
           "जल्दी मार गिराने का बोनस", "Un premio per un abbattimento rapido", "速攻ボーナス", "빠른 격파 보너스", "Een bonus voor een snelle vernietiging",
           "Premia za szybkie zestrzelenie", "Um bônus pela destruição rápida", "Премия за быстрое уничтожение", "速杀奖金")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")
d_end = L("One carrier fewer in our space. The Vossk will build another, and we'll call you again.", "حاملة أقل في فضائنا. سيبني الفوسك أخرى، وسنستدعيك من جديد.",
          "Ein Träger weniger in unserem Raum. Die Vossk bauen einen neuen, und wir rufen dich wieder.", "Un portadrones menos en nuestro espacio. Los vossk construirán otro, y te volveremos a llamar.",
          "Un porteur de moins dans notre espace. Les Vossk en construiront un autre, et on te rappellera.", "हमारे अंतरिक्ष में एक वाहक कम। वॉस्क दूसरा बनाएँगे, और हम तुम्हें फिर बुलाएँगे।",
          "Una portadroni in meno nel nostro spazio. I Vossk ne costruiranno un'altra, e ti richiameremo.", "我々の宙域から母艦が一隻減った。ヴォスクはまた造るだろうし、そのときはまた呼ぶ。",
          "우리 영역에서 모함 하나가 줄었다. 보스크는 또 만들 테고, 그럼 또 부르겠다.", "Eén drager minder in onze ruimte. De Vossk bouwen er een nieuwe, en dan bellen we je weer.",
          "O jeden lotniskowiec mniej w naszej przestrzeni. Vossk zbudują następny, a my znów cię wezwiemy.", "Um porta-drones a menos no nosso espaço. Os vossk vão construir outro, e vamos te chamar de novo.",
          "На один носитель в нашем пространстве меньше. Восски построят новый, и мы снова тебя позовём.", "我们的空域少了一艘母舰。沃斯克还会再造，到时候再叫你。")

ST = "{st}"
HIVE = (150000, 30000, 380000)
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": KOV, "offer": offer,
    "stations": [20, 21, 23, 24, 40, 41, 42, 43, 44, 75, 76, 77, 79],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 55000, "startsWhen": "rank >= 4",
    "variables": [{"name": n, "value": 0} for n in ["st", "live", "drones", "t0"]],
    "steps": [
        setv("st", "missionstation"),
        dialog((KOV, d1)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "The Hive (a tough Vossk hull) holds still far out; every 30 s while it lives it launches drones, more as time goes on, up to 18 per surviving pilot in the orbit. Quick kill bonus under 3 min."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 63, "count": 1, "race": "vossk", "behaviour": "enemy", "name": "Hive",
         "at": " ".join(map(str, HIVE)), "hull": "6 + 2 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        {"type": "shipaction", "ship": "Hive", "action": "hold"},
        setv("live", 1),
        setv("t0", "time"),
        {"type": "waypoint", "station": ST, "at": " ".join(map(str, HIVE))},
        {"type": "objective", "text": o_kill, "station": ST},
        iff("players >= 2", [radio(KOV, r_role1, "@a[role=1]"), radio(KOV, r_role2, "@a[role=!1]")]),
        {"type": "music", "track": "battle"},
        {"type": "every", "seconds": 30, "steps": [
            iff("live == 1 and alive(Hive) > 0 and drones < 18", [
                radio(KOV, r_launch),
                {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 9, "count": "1 + floor(drones / 6)", "race": "vossk", "behaviour": "enemy",
                 "name": "Drone", "at": f"{HIVE[0] - 8000} {HIVE[1]} {HIVE[2] - 8000}"},
                setv("drones", "drones + 1 + floor(drones / 6)"),
                {"type": "objective", "text": o_kill, "station": ST},
            ]),
        ]},
        {"type": "wait", "seconds": 4},
        {"type": "waituntil", "condition": "alive(Hive) == 0"},
        setv("live", 0),
        iff("time - t0 < 180", [{"type": "reward", "credits": "20000", "title": t_fast}, {"type": "points", "who": "@a[role=1]", "amount": 3}]),
        radio(KOV, r_dead),
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "wait", "seconds": 3},
        {"type": "waituntil", "condition": "alive(Drone) == 0 or time > 900"},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        dialog((KOV, d_end)),
        {"type": "standing", "race": "terran", "amount": 5},
        {"type": "complete"},
    ],
}
write("the_hive", mission, sys.argv[1])
