# Writes Resources/GoF2Base/events/highway_robbery.gof2mission.bytes: python -I highway_robbery.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

RIX = "pirate male Fence Rix"
POL = "terran male Police Captain Maro"

title = L("Highway Robbery", "سطو على الطريق", "Straßenraub", "Asalto en ruta", "Vol de grand chemin", "राजमार्ग डकैती", "Rapina in rotta",
          "街道強盗", "노상강도", "Struikroverij", "Napad na szlaku", "Assalto na rota", "Грабёж на трассе", "拦路抢劫")
offer = L(
    "A Terran payroll convoy passes through here today, and I know its route. You hit it, I fence what falls out, we split. The escort is light. The police are not, so be gone before they arrive. Bring friends: more guns, faster work.",
    "قافلة رواتب تيرانية تمر من هنا اليوم، وأنا أعرف طريقها. أنت تهاجمها، وأنا أصرّف ما يسقط منها، ونتقاسم. المرافقة خفيفة. أما الشرطة فلا، لذا اختفِ قبل وصولها. أحضر أصدقاء: مدافع أكثر، عمل أسرع.",
    "Ein terranischer Lohnkonvoi kommt heute hier durch, und ich kenne seine Route. Du schlägst zu, ich verhökere, was herausfällt, wir teilen. Die Eskorte ist schwach. Die Polizei nicht, also sei weg, bevor sie kommt. Bring Freunde mit: mehr Kanonen, schnellere Arbeit.",
    "Hoy pasa por aquí un convoy terrano con nóminas, y conozco su ruta. Tú lo asaltas, yo coloco lo que caiga, repartimos. La escolta es ligera. La policía no, así que lárgate antes de que llegue. Trae amigos: más cañones, trabajo más rápido.",
    "Un convoi de soldes terrien passe par ici aujourd'hui, et je connais sa route. Tu l'attaques, je revends ce qui tombe, on partage. L'escorte est légère. La police, non, alors file avant qu'elle arrive. Amène des amis : plus de canons, travail plus rapide.",
    "आज यहाँ से एक टेरन वेतन काफ़िला गुज़रेगा, और मुझे उसका रास्ता पता है। तुम हमला करो, जो गिरे वह मैं बेचूँगा, आधा-आधा। रक्षक कम हैं। पुलिस कम नहीं, तो उसके आने से पहले निकल जाना। दोस्त ले आओ: ज़्यादा तोपें, जल्दी काम।",
    "Oggi passa di qui un convoglio terrestre con le paghe, e conosco la sua rotta. Tu lo colpisci, io rivendo quello che cade, dividiamo. La scorta è leggera. La polizia no, quindi sparisci prima che arrivi. Porta amici: più cannoni, lavoro più veloce.",
    "今日ここをテラン軍の給料輸送船団が通る。ルートは分かっている。お前が襲い、こぼれた物は俺がさばき、山分けだ。護衛は手薄。警察はそうじゃないから、来る前に消えろ。仲間を連れてこい。砲が多いほど仕事は早い。",
    "오늘 테란 급여 수송선단이 여기를 지나간다. 경로는 내가 안다. 네가 털고, 떨어진 건 내가 처분하고, 나눠 갖는다. 호위는 약하다. 경찰은 아니니 오기 전에 사라져라. 친구를 데려와라. 포가 많을수록 일이 빠르다.",
    "Vandaag komt hier een Terraans soldijkonvooi langs, en ik ken de route. Jij slaat toe, ik verpats wat eruit valt, we delen. Het escorte is licht. De politie niet, dus wees weg voor die er is. Neem vrienden mee: meer kanonnen, sneller werk.",
    "Dziś przelatuje tędy terrański konwój z żołdem, a ja znam jego trasę. Ty uderzasz, ja upłynniam, co wypadnie, dzielimy się. Eskorta jest lekka. Policja nie, więc zniknij, zanim przyleci. Weź przyjaciół: więcej dział, szybsza robota.",
    "Um comboio de pagamento terráqueo passa por aqui hoje, e eu conheço a rota. Você ataca, eu revendo o que cair, dividimos. A escolta é leve. A polícia não, então suma antes que ela chegue. Traga amigos: mais canhões, trabalho mais rápido.",
    "Сегодня здесь пройдёт терранский конвой с жалованьем, и я знаю его маршрут. Ты бьёшь, я сбываю, что вывалится, делим. Охрана слабая. Полиция — нет, так что исчезни до её прихода. Бери друзей: больше пушек — быстрее дело.",
    "今天有支人类军饷运输队从这里经过，我知道它的航线。你动手，掉出来的东西我来销赃，五五分。护航很薄弱。警察可不弱，所以在他们到之前溜走。带上朋友：炮越多，活越快。")
d1 = L("Two freighters and their escort. Knock the escort down first, then crack the freighters open. Their cargo spills when they go.",
       "سفينتا شحن ومرافقتهما. أسقط المرافقين أولًا، ثم افتح سفينتي الشحن. حمولتهما تنسكب حين تتحطمان.",
       "Zwei Frachter und ihre Eskorte. Erst die Eskorte runterholen, dann die Frachter knacken. Ihre Ladung fliegt raus, wenn sie platzen.",
       "Dos cargueros y su escolta. Derriba primero la escolta y luego revienta los cargueros. Su carga se esparce cuando caen.",
       "Deux cargos et leur escorte. Abats d'abord l'escorte, puis ouvre les cargos. Leur cargaison se répand quand ils sautent.",
       "दो मालवाहक और उनके रक्षक। पहले रक्षकों को गिराओ, फिर मालवाहकों को तोड़ो। टूटते ही उनका माल बिखर जाएगा।",
       "Due cargo e la loro scorta. Abbatti prima la scorta, poi apri i cargo. Il carico si sparge quando saltano.",
       "貨物船二隻と護衛だ。先に護衛を落とし、それから貨物船を割れ。沈めば積荷がこぼれる。",
       "화물선 두 척과 호위다. 먼저 호위를 떨어뜨리고, 그다음 화물선을 깨라. 부서지면 화물이 쏟아진다.",
       "Twee vrachtschepen en hun escorte. Haal eerst het escorte neer, kraak dan de vrachtschepen. Hun lading valt eruit als ze knappen.",
       "Dwa frachtowce i ich eskorta. Najpierw zestrzel eskortę, potem rozbij frachtowce. Ładunek wysypie się, gdy pękną.",
       "Dois cargueiros e sua escolta. Derrube a escolta primeiro, depois arrebente os cargueiros. A carga se espalha quando eles caem.",
       "Два грузовика и охрана. Сначала сбей охрану, потом вскрой грузовики. Груз высыплется, когда они лопнут.",
       "两艘货船加护航。先打掉护航，再把货船砸开。它们一炸，货就撒出来了。")
d2 = L("The police answer the convoy's distress call in about two minutes. When they show up, run for Mido and dock there. They won't follow you that far.",
       "الشرطة ستستجيب لاستغاثة القافلة خلال دقيقتين تقريبًا. حين يظهرون، اهرب إلى ميدو وارسُ هناك. لن يلحقوا بك إلى ذلك الحد.",
       "Die Polizei antwortet auf den Notruf des Konvois in etwa zwei Minuten. Wenn sie auftaucht, flieh nach Mido und docke dort. So weit folgt sie dir nicht.",
       "La policía responderá a la llamada de socorro del convoy en unos dos minutos. Cuando aparezca, huye a Mido y atraca allí. No te seguirán tan lejos.",
       "La police répondra à l'appel de détresse du convoi dans deux minutes environ. Quand elle arrive, file vers Mido et amarre-toi là-bas. Elle ne te suivra pas aussi loin.",
       "पुलिस लगभग दो मिनट में काफ़िले की पुकार का जवाब देगी। वे दिखें तो मीडो की ओर भागो और वहीं डॉक करो। वे इतनी दूर पीछा नहीं करेंगे।",
       "La polizia risponderà alla chiamata di soccorso del convoglio in circa due minuti. Quando arriva, scappa verso Mido e attracca lì. Non ti seguiranno fin là.",
       "警察は二分ほどで船団の救難信号に応える。現れたらミドへ逃げてそこに着艦しろ。そこまでは追ってこない。",
       "경찰은 2분쯤 뒤에 선단의 구조 요청에 응답한다. 나타나면 미도로 도망쳐서 거기 도킹해라. 거기까진 안 쫓아온다.",
       "De politie beantwoordt de noodoproep van het konvooi in zo'n twee minuten. Als ze opduiken, vlucht je naar Mido en leg je daar aan. Zo ver volgen ze je niet.",
       "Policja odpowie na wezwanie konwoju za jakieś dwie minuty. Gdy się pojawią, uciekaj do Mido i tam zadokuj. Tak daleko za tobą nie polecą.",
       "A polícia responde ao pedido de socorro do comboio em uns dois minutos. Quando aparecerem, fuja para Mido e atraque lá. Eles não vão te seguir até lá.",
       "Полиция ответит на сигнал конвоя минуты через две. Когда появится — беги на Мидо и стыкуйся там. Так далеко за тобой не пойдут.",
       "警察大约两分钟后会回应运输队的求救。他们一出现，你就逃往米多并在那里对接。他们不会追那么远。")
o_launch = L("Launch and intercept the convoy", "انطلق واعترض القافلة", "Starte und fang den Konvoi ab", "Despega e intercepta el convoy", "Décolle et intercepte le convoi",
             "उड़ान भरो और काफ़िले को रोको", "Decolla e intercetta il convoglio", "発進して船団を迎撃せよ", "출격해서 선단을 요격하라", "Vertrek en onderschep het konvooi",
             "Wystartuj i przechwyć konwój", "Decole e intercepte o comboio", "Взлетай на перехват конвоя", "起飞拦截运输队")
o_hit = L("Destroy the escort and the payroll freighters", "دمّر المرافقة وسفن شحن الرواتب", "Zerstöre die Eskorte und die Lohnfrachter", "Destruye la escolta y los cargueros con las nóminas",
          "Détruis l'escorte et les cargos de soldes", "रक्षकों और वेतन मालवाहकों को नष्ट करो", "Distruggi la scorta e i cargo delle paghe", "護衛と給料輸送船を撃破せよ",
          "호위와 급여 화물선을 파괴하라", "Vernietig het escorte en de soldijvrachtschepen", "Zniszcz eskortę i frachtowce z żołdem", "Destrua a escolta e os cargueiros do pagamento",
          "Уничтожь охрану и грузовики с жалованьем", "摧毁护航和军饷货船")
r_role1 = L("You take the escort. Keep them busy.", "أنت تتولى المرافقين. أشغلهم.", "Du übernimmst die Eskorte. Halt sie beschäftigt.", "Tú encárgate de la escolta. Mantenla ocupada.",
            "Toi, occupe-toi de l'escorte. Tiens-la occupée.", "रक्षक तुम्हारे ज़िम्मे। उन्हें उलझाए रखो।", "Tu pensa alla scorta. Tienila impegnata.", "お前は護衛を相手しろ。釘付けにしとけ。",
            "너는 호위를 맡아라. 붙잡아 둬.", "Jij neemt het escorte. Houd ze bezig.", "Ty bierzesz eskortę. Zajmij ich.", "Você fica com a escolta. Mantenha-os ocupados.",
            "Ты на охране. Займи их.", "你对付护航。缠住他们。")
r_role2 = L("The rest of you, go straight for the freighters.", "أما البقية فاتجهوا مباشرة نحو سفن الشحن.", "Der Rest geht direkt auf die Frachter.", "Los demás, id directos a por los cargueros.",
            "Les autres, foncez droit sur les cargos.", "बाकी सब सीधे मालवाहकों पर टूट पड़ो।", "Voi altri, dritti sui cargo.", "残りは真っすぐ貨物船を狙え。",
            "나머지는 곧장 화물선으로 가라.", "De rest gaat recht op de vrachtschepen af.", "Reszta prosto na frachtowce.", "O resto, direto nos cargueiros.",
            "Остальные — прямо на грузовики.", "其余人直扑货船。")
r_escort = L("Pirates on the convoy! All escorts, engage!", "قراصنة على القافلة! كل المرافقين، اشتبكوا!", "Piraten am Konvoi! Alle Eskorten, angreifen!",
             "¡Piratas en el convoy! ¡Todas las escoltas, a combatir!", "Pirates sur le convoi ! Toutes les escortes, engagez !", "काफ़िले पर डाकू! सभी रक्षक, भिड़ जाओ!",
             "Pirati sul convoglio! Tutte le scorte, ingaggiate!", "船団に海賊！全護衛、交戦せよ！", "선단에 해적이다! 전 호위기, 교전하라!",
             "Piraten bij het konvooi! Alle escortes, aanvallen!", "Piraci przy konwoju! Wszystkie eskorty, do ataku!", "Piratas no comboio! Todas as escoltas, ataquem!",
             "Пираты у конвоя! Всем эскортам — в бой!", "运输队遭海盗袭击！所有护航机，交战！")
r_police = L("Police! Convoy raiders, power down and prepare to be boarded!", "الشرطة! يا مهاجمي القافلة، أطفئوا محركاتكم واستعدوا للصعود!",
             "Polizei! Konvoiräuber, Antrieb aus und auf Entern vorbereiten!", "¡Policía! Asaltantes del convoy, apagad motores y preparaos para el abordaje!",
             "Police ! Pilleurs du convoi, coupez vos moteurs et préparez-vous à être abordés !", "पुलिस! काफ़िले के लुटेरो, इंजन बंद करो और तलाशी के लिए तैयार रहो!",
             "Polizia! Predoni del convoglio, spegnete i motori e preparatevi all'abbordaggio!", "警察だ！船団襲撃犯、動力を落として臨検に備えろ！",
             "경찰이다! 선단 습격범들, 동력을 끄고 승선 검문에 대비하라!", "Politie! Konvooirovers, motoren uit en bereid je voor op enteren!",
             "Policja! Napastnicy konwoju, wyłączyć napęd i przygotować się do abordażu!", "Polícia! Atacantes do comboio, desliguem os motores e preparem-se para a abordagem!",
             "Полиция! Налётчики, глушите двигатели и готовьтесь к досмотру!", "警察！劫船者，关闭动力，准备接受登船检查！")
r_run = L("That's the law. Grab what you can and run for Mido!", "هذه هي الشرطة. خذ ما تستطيع واهرب إلى ميدو!", "Das ist das Gesetz. Schnapp dir, was du kannst, und ab nach Mido!",
          "Esa es la ley. ¡Coge lo que puedas y huye a Mido!", "C'est la loi. Prends ce que tu peux et file vers Mido !", "क़ानून आ गया। जो मिले उठाओ और मीडो भागो!",
          "È la legge. Prendi quel che puoi e scappa verso Mido!", "法の番人だ。取れるだけ取ってミドへ逃げろ！", "법이 왔다. 챙길 수 있는 만큼 챙겨서 미도로 튀어!",
          "Daar is de wet. Pak wat je kunt en vlucht naar Mido!", "To prawo. Bierz, co się da, i uciekaj do Mido!", "É a lei. Pegue o que puder e fuja para Mido!",
          "Это закон. Хватай что можешь и беги на Мидо!", "条子来了。能拿多少拿多少，快逃去米多！")
o_run = L("Escape to Mido and dock", "اهرب إلى ميدو وارسُ", "Flieh nach Mido und docke an", "Huye a Mido y atraca", "Fuis vers Mido et amarre-toi",
          "मीडो भागो और डॉक करो", "Fuggi a Mido e attracca", "ミドへ逃げて着艦せよ", "미도로 도망쳐 도킹하라", "Vlucht naar Mido en leg aan",
          "Uciekaj do Mido i zadokuj", "Fuja para Mido e atraque", "Беги на Мидо и стыкуйся", "逃往米多并对接")
t_haul = L("Your cut of the haul", "حصتك من الغنيمة", "Dein Anteil an der Beute", "Tu parte del botín", "Ta part du butin", "लूट में तुम्हारा हिस्सा",
           "La tua parte del bottino", "獲物の分け前", "약탈품 네 몫", "Jouw deel van de buit", "Twoja działka z łupu", "Sua parte do saque",
           "Твоя доля добычи", "你那份赃款")
d_end = L("Clean work. The payroll's already sold, and nobody saw your faces. Well, the police did. Lie low for a while.",
          "عمل نظيف. الرواتب بيعت بالفعل ولم يرَ أحد وجوهكم. حسنًا، الشرطة رأتها. اختفوا لفترة.",
          "Saubere Arbeit. Die Löhne sind schon verkauft, und niemand hat eure Gesichter gesehen. Na ja, die Polizei schon. Taucht eine Weile unter.",
          "Trabajo limpio. Las nóminas ya están vendidas y nadie os vio la cara. Bueno, la policía sí. Pasad desapercibidos un tiempo.",
          "Du travail propre. Les soldes sont déjà vendues, et personne n'a vu vos visages. Enfin, la police si. Faites-vous oublier un moment.",
          "साफ़ काम। वेतन पहले ही बिक चुका है, और किसी ने तुम्हारे चेहरे नहीं देखे। ख़ैर, पुलिस ने देखे। कुछ दिन छिपकर रहो।",
          "Lavoro pulito. Le paghe sono già vendute e nessuno ha visto le vostre facce. Be', la polizia sì. State nell'ombra per un po'.",
          "きれいな仕事だ。給料はもう売れたし、誰も顔は見ていない。まあ、警察は見たがな。しばらく大人しくしてろ。",
          "깔끔했다. 급여는 이미 팔렸고 아무도 얼굴을 못 봤다. 뭐, 경찰은 봤지만. 한동안 조용히 지내라.",
          "Net werk. De soldij is al verkocht, en niemand heeft jullie gezichten gezien. Nou ja, de politie wel. Hou je een tijdje gedeisd.",
          "Czysta robota. Żołd już sprzedany i nikt nie widział waszych twarzy. No, policja widziała. Przyczajcie się na jakiś czas.",
          "Trabalho limpo. O pagamento já foi vendido, e ninguém viu seus rostos. Bem, a polícia viu. Fiquem na moita por um tempo.",
          "Чистая работа. Жалованье уже продано, и ваших лиц никто не видел. Ну, полиция видела. Заляжьте на дно.",
          "干得干净。军饷已经卖掉了，没人看见你们的脸。好吧，警察看见了。先避避风头。")

ST = "{st}"
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": RIX, "offer": offer,
    "stations": [70, 71, 72, 73, 74],
    "players": [1, 6], "takers": "any", "chance": 20, "reward": 40000, "startsWhen": "rank >= 3",
    "variables": [{"name": n, "value": 0} for n in ["st", "hit", "police", "cracked"]],
    "steps": [
        setv("st", "missionstation"),
        dialog((RIX, d1), (RIX, d2)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Magnetar stations; the escape is to Mido (78, Var Hastra's system), whatever the police are doing. Paid per freighter cracked; the police arrive after 2 min."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 2, "race": "terran", "behaviour": "neutral", "name": "Payroll", "at": "60000 4000 200000", "hull": "2 + 0.5 * (players - 1)"},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 7, "count": "2 + floor(players / 2)", "race": "terran", "behaviour": "neutral", "name": "Convoy Guard", "at": "64000 6000 196000"},
        {"type": "wait", "seconds": 3},
        {"type": "shiproute", "ship": "Payroll", "route": "station 60000 4000 200000 / station 0 6000 120000 / station -80000 0 60000", "speed": 0.8, "then": "jump"},
        {"type": "shipfollow", "ship": "Convoy Guard", "leader": "ship Payroll", "escort": True, "offset": "0 800 -2500"},
        {"type": "waypoint", "station": ST, "at": "60000 4000 200000"},
        {"type": "objective", "text": o_hit, "station": ST},
        iff("players >= 2", [radio(RIX, r_role1, "@a[role=1]"), radio(RIX, r_role2, "@a[role=!1]")]),
        setv("hit", 1),
        {"type": "every", "seconds": 1, "steps": [
            # the first shot: the convoy turns on the squad
            iff("hit == 1 and (alive(Payroll) < 2 or alive(Convoy Guard) < 2 + floor(players / 2))", [
                setv("hit", 2), radio(POL, r_escort), {"type": "shipattack", "ship": "Convoy Guard", "target": "player"},
                {"type": "provoke", "race": "terran"},
            ]),
        ]},
        {"type": "waituntil", "condition": "hit == 2 or time > 240"},
        {"type": "music", "track": "battle"},
        {"type": "wait", "seconds": 120},
        setv("cracked", "2 - alive(Payroll)"),
        setv("police", 1),
        {"type": "checkpoint", "name": "police"},
        radio(POL, r_police),
        {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 5, "count": "2 + players", "race": "terran", "behaviour": "enemy", "name": "Police", "at": "0 10000 60000",
         "guns": 1.2},
        radio(RIX, r_run),
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": 78, "dock": True, "objective": o_run},
        {"type": "reward", "credits": "cracked * 25000", "title": t_haul},
        dialog((RIX, d_end)),
        {"type": "standing", "race": "terran", "amount": -10},
        {"type": "complete"},
    ],
}
write("highway_robbery", mission, sys.argv[1])
