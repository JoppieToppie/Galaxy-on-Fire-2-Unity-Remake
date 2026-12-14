# Writes Resources/GoF2Base/events/evacuation.gof2mission.bytes: python -I evacuation.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

HAR = "terran male Station Chief Harlan"

title = L("Evacuation", "الإجلاء", "Evakuierung", "Evacuación", "Évacuation", "निकासी", "Evacuazione", "避難", "대피", "Evacuatie", "Ewakuacja", "Evacuação", "Эвакуация", "撤离")
offer = L(
    "A Vossk battleship is shelling this station, and the shields won't hold long. My people are leaving in shuttles, a few at a time, for the jump point. Keep the Vossk fighters off them. You won't sink that battleship, so don't try. Unless you're very good.",
    "بارجة فوسك تقصف هذه المحطة، والدروع لن تصمد طويلًا. شعبي يغادرون في مكوكات، بضعة في كل مرة، نحو نقطة القفز. أبعد مقاتلات الفوسك عنهم. لن تُغرق تلك البارجة، فلا تحاول. إلا إن كنت بارعًا جدًا.",
    "Ein Vossk-Schlachtschiff beschießt diese Station, und die Schilde halten nicht lange. Meine Leute fliehen in Shuttles, ein paar auf einmal, zum Sprungpunkt. Halt ihnen die Vossk-Jäger vom Leib. Das Schlachtschiff versenkst du nicht, also versuch es gar nicht. Außer du bist sehr gut.",
    "Un acorazado vossk está bombardeando esta estación y los escudos no aguantarán mucho. Mi gente se marcha en lanzaderas, unas pocas cada vez, hacia el punto de salto. Mantén a los cazas vossk lejos de ellas. Ese acorazado no lo vas a hundir, así que ni lo intentes. A menos que seas muy bueno.",
    "Un cuirassé vossk pilonne cette station, et les boucliers ne tiendront pas longtemps. Mes gens partent en navettes, quelques-unes à la fois, vers le point de saut. Tiens les chasseurs vossk loin d'elles. Ce cuirassé, tu ne le couleras pas, alors n'essaie pas. Sauf si tu es très bon.",
    "एक वॉस्क युद्धपोत इस स्टेशन पर गोले बरसा रहा है, और कवच ज़्यादा देर नहीं टिकेंगे। मेरे लोग शटलों में, कुछ-कुछ करके, जंप पॉइंट की ओर निकल रहे हैं। वॉस्क लड़ाकुओं को उनसे दूर रखो। उस युद्धपोत को तुम नहीं डुबा पाओगे, तो कोशिश मत करना। जब तक कि तुम बहुत अच्छे न हो।",
    "Una corazzata vossk sta bombardando questa stazione, e gli scudi non reggeranno a lungo. La mia gente parte in navette, poche alla volta, verso il punto di salto. Tieni lontani i caccia vossk. Quella corazzata non la affonderai, quindi non provarci. A meno che tu non sia molto bravo.",
    "ヴォスクの戦艦がこのステーションを砲撃していて、シールドは長くもたない。住民はシャトルで少しずつジャンプポイントへ逃げている。ヴォスクの戦闘機を近づけるな。あの戦艦は沈められないから狙うな。よほどの腕でない限りはな。",
    "보스크 전함이 이 정거장을 포격하고 있고 방어막은 오래 못 버틴다. 우리 사람들이 셔틀로 몇 척씩 점프 지점으로 떠난다. 보스크 전투기를 그들에게서 떼어 놔라. 저 전함은 못 가라앉힐 테니 시도하지 마라. 아주 뛰어나다면 모를까.",
    "Een Vossk-slagschip beschiet dit station, en de schilden houden het niet lang. Mijn mensen vertrekken in shuttles, een paar tegelijk, naar het sprongpunt. Hou de Vossk-jagers bij ze weg. Dat slagschip krijg je niet neer, dus probeer het niet. Tenzij je heel goed bent.",
    "Pancernik Vossków ostrzeliwuje tę stację, a osłony długo nie wytrzymają. Moi ludzie odlatują wahadłowcami, po kilka naraz, do punktu skoku. Trzymaj myśliwce Vossków z dala od nich. Tego pancernika nie zatopisz, więc nie próbuj. Chyba że jesteś naprawdę dobry.",
    "Um encouraçado vossk está bombardeando esta estação, e os escudos não vão aguentar muito. Meu povo está partindo em naves auxiliares, algumas de cada vez, rumo ao ponto de salto. Mantenha os caças vossk longe delas. Você não vai afundar aquele encouraçado, então nem tente. A não ser que seja muito bom.",
    "Восский линкор обстреливает эту станцию, и щиты долго не продержатся. Мои люди уходят на шаттлах, по несколько, к точке прыжка. Не подпускай к ним восские истребители. Линкор тебе не потопить, так что и не пытайся. Если только ты не очень хорош.",
    "一艘沃斯克战列舰正在炮击这座空间站，护盾撑不了多久。我的人正分批乘穿梭机撤往跃迁点。别让沃斯克战机靠近他们。那艘战列舰你打不沉，所以别试。除非你非常厉害。")
o_launch = L("Launch and cover the evacuation", "انطلق وغطِّ الإجلاء", "Starte und decke die Evakuierung", "Despega y cubre la evacuación", "Décolle et couvre l'évacuation",
             "उड़ान भरो और निकासी को सुरक्षा दो", "Decolla e copri l'evacuazione", "発進して避難を援護せよ", "출격해서 대피를 엄호하라", "Vertrek en dek de evacuatie",
             "Wystartuj i osłaniaj ewakuację", "Decole e cubra a evacuação", "Взлетай и прикрывай эвакуацию", "起飞掩护撤离")
o_cover = L("Cover the shuttles to the jump point ({out} out, {lost} lost)", "غطِّ المكوكات حتى نقطة القفز ({out} خرجت، {lost} فُقدت)",
            "Decke die Shuttles bis zum Sprungpunkt ({out} raus, {lost} verloren)", "Cubre las lanzaderas hasta el punto de salto ({out} fuera, {lost} perdidas)",
            "Couvre les navettes jusqu'au point de saut ({out} parties, {lost} perdues)", "शटलों को जंप पॉइंट तक सुरक्षा दो ({out} निकलीं, {lost} खोईं)",
            "Copri le navette fino al punto di salto ({out} fuori, {lost} perse)", "シャトルをジャンプポイントまで援護せよ（脱出{out}、喪失{lost}）",
            "셔틀을 점프 지점까지 엄호하라 (탈출 {out}, 손실 {lost})", "Dek de shuttles tot het sprongpunt ({out} weg, {lost} verloren)",
            "Osłaniaj wahadłowce do punktu skoku ({out} uciekło, {lost} straconych)", "Cubra as naves até o ponto de salto ({out} fora, {lost} perdidas)",
            "Прикрывай шаттлы до точки прыжка (ушло {out}, потеряно {lost})", "掩护穿梭机到跃迁点（已撤出{out}，损失{lost}）")
r_batch = L("Next shuttles away! Cover them!", "المكوكات التالية انطلقت! غطّوها!", "Die nächsten Shuttles sind unterwegs! Deckt sie!", "¡Siguientes lanzaderas en marcha! ¡Cubridlas!",
            "Navettes suivantes parties ! Couvrez-les !", "अगली शटलें रवाना! उन्हें सुरक्षा दो!", "Partite le prossime navette! Copritele!", "次のシャトル発進！援護しろ！",
            "다음 셔틀 출발! 엄호해!", "Volgende shuttles vertrokken! Dek ze!", "Następne wahadłowce w drodze! Osłaniajcie je!", "Próximas naves saindo! Cubram-nas!",
            "Следующие шаттлы пошли! Прикройте их!", "下一批穿梭机出发了！掩护它们！")
r_role1 = L("You fly with the shuttles, all the way to the jump point and back.", "أنت تطير مع المكوكات حتى نقطة القفز وتعود.",
            "Du fliegst mit den Shuttles, ganz bis zum Sprungpunkt und zurück.", "Tú vuela con las lanzaderas hasta el punto de salto y vuelve.",
            "Toi, vole avec les navettes jusqu'au point de saut, et reviens.", "तुम शटलों के साथ जंप पॉइंट तक उड़ो और लौट आओ।",
            "Tu vola con le navette fino al punto di salto e ritorno.", "お前はシャトルとジャンプポイントまで飛んで、また戻ってこい。",
            "너는 셔틀과 함께 점프 지점까지 날아갔다 돌아와라.", "Jij vliegt met de shuttles mee tot het sprongpunt en terug.",
            "Ty lecisz z wahadłowcami do punktu skoku i z powrotem.", "Você voa com as naves até o ponto de salto e volta.",
            "Ты летишь с шаттлами до точки прыжка и обратно.", "你跟着穿梭机飞到跃迁点再回来。")
r_role2 = L("The rest of you, keep their fighters busy around the station.", "أما البقية فأشغلوا مقاتلاتهم حول المحطة.",
            "Der Rest hält ihre Jäger rund um die Station beschäftigt.", "Los demás, mantened ocupados a sus cazas alrededor de la estación.",
            "Les autres, occupez leurs chasseurs autour de la station.", "बाकी सब स्टेशन के आसपास उनके लड़ाकुओं को उलझाए रखो।",
            "Voi altri, tenete impegnati i loro caccia intorno alla stazione.", "残りはステーション周りで奴らの戦闘機を引きつけろ。",
            "나머지는 정거장 주변에서 적 전투기를 붙잡아 둬라.", "De rest houdt hun jagers rond het station bezig.",
            "Reszta zajmuje ich myśliwce wokół stacji.", "O resto, mantenha os caças deles ocupados em volta da estação.",
            "Остальные — связывайте их истребители у станции.", "其余人在空间站周围缠住他们的战机。")
v_bomb = L("The station falls today. Kill the little boats.", "المحطة تسقط اليوم. اقتلوا القوارب الصغيرة.", "Die Station fällt heute. Tötet die kleinen Boote.",
           "La estación cae hoy. Matad los botecitos.", "La station tombe aujourd'hui. Tuez les petits bateaux.", "आज स्टेशन गिरेगा। छोटी नावों को मार डालो।",
           "La stazione cade oggi. Uccidete le barchette.", "今日ステーションは落ちる。小舟を殺せ。", "오늘 정거장은 무너진다. 작은 배들을 죽여라.",
           "Het station valt vandaag. Dood de bootjes.", "Stacja dziś padnie. Zabić łódeczki.", "A estação cai hoje. Matem os barquinhos.",
           "Станция падёт сегодня. Убейте лодочки.", "这座站今天就会陷落。杀掉那些小船。")
r_done = L("That's the last shuttle! Everyone who could get out is out.", "هذا آخر مكوك! كل من استطاع الخروج خرج.", "Das war das letzte Shuttle! Alle, die rauskonnten, sind draußen.",
           "¡Es la última lanzadera! Todo el que podía salir ha salido.", "C'est la dernière navette ! Tous ceux qui pouvaient partir sont partis.",
           "यह आख़िरी शटल है! जो भी निकल सकता था, निकल गया।", "È l'ultima navetta! Chiunque potesse uscire è uscito.", "最後のシャトルだ！逃げられる者はみんな逃げた。",
           "마지막 셔틀이다! 나갈 수 있는 사람은 다 나갔다.", "Dat is de laatste shuttle! Iedereen die weg kon, is weg.", "To ostatni wahadłowiec! Wszyscy, którzy mogli, uciekli.",
           "É a última nave! Todos que podiam sair saíram.", "Это последний шаттл! Все, кто мог уйти, ушли.", "最后一架穿梭机！能走的都走了。")
t_saved = L("For every shuttle that got away", "عن كل مكوك نجا", "Für jedes entkommene Shuttle", "Por cada lanzadera que escapó", "Pour chaque navette qui s'est échappée",
            "हर बच निकली शटल के लिए", "Per ogni navetta che è fuggita", "脱出したシャトルごとに", "탈출한 셔틀마다", "Voor elke shuttle die ontsnapte",
            "Za każdy wahadłowiec, który uciekł", "Por cada nave que escapou", "За каждый ушедший шаттл", "每架成功撤离的穿梭机")
t_sunk = L("You sank the battleship", "لقد أغرقت البارجة", "Du hast das Schlachtschiff versenkt", "Hundiste el acorazado", "Tu as coulé le cuirassé", "तुमने युद्धपोत डुबो दिया",
           "Hai affondato la corazzata", "戦艦を沈めた", "전함을 격침했다", "Je hebt het slagschip tot zinken gebracht", "Zatopiłeś pancernik", "Você afundou o encouraçado",
           "Ты потопил линкор", "你击沉了战列舰")
o_jump = L("Dock at the station: the battleship has gone", "ارسُ في المحطة: لقد رحلت البارجة", "Docke an der Station: Das Schlachtschiff ist weg",
           "Atraca en la estación: el acorazado se ha ido", "Amarre-toi à la station : le cuirassé est parti", "स्टेशन पर डॉक करो: युद्धपोत चला गया",
           "Attracca alla stazione: la corazzata se n'è andata", "ステーションに着艦せよ：戦艦は去った", "정거장에 도킹하라: 전함이 떠났다",
           "Leg aan bij het station: het slagschip is weg", "Zadokuj na stacji: pancernik odleciał", "Atraque na estação: o encouraçado foi embora",
           "Пристыкуйся к станции: линкор ушёл", "在空间站对接：战列舰已经离开")
d_end = L("Station Chief Harlan sends this through the relief office: everyone you saved signed the thank-you note. It's a long note.",
          "يرسل رئيس المحطة هارلان هذا عبر مكتب الإغاثة: كل من أنقذتهم وقّعوا رسالة الشكر. إنها رسالة طويلة.",
          "Stationschef Harlan schickt das über das Hilfsbüro: Alle, die du gerettet hast, haben die Dankeskarte unterschrieben. Es ist eine lange Karte.",
          "El jefe de estación Harlan envía esto a través de la oficina de ayuda: todos los que salvaste firmaron la nota de agradecimiento. Es una nota larga.",
          "Le chef de station Harlan transmet ceci par le bureau des secours : tous ceux que tu as sauvés ont signé le mot de remerciement. C'est un long mot.",
          "स्टेशन प्रमुख हार्लन ने राहत दफ़्तर के ज़रिए यह भेजा है: जिन्हें तुमने बचाया, उन सबने धन्यवाद-पत्र पर दस्तख़त किए। लंबा पत्र है।",
          "Il capo stazione Harlan manda questo tramite l'ufficio soccorsi: tutti quelli che hai salvato hanno firmato il biglietto di ringraziamento. È un biglietto lungo.",
          "ハーラン所長から救援事務所経由で届いた。お前が救った全員が礼状に署名したそうだ。長い礼状だ。",
          "정거장장 할런이 구호 사무소를 통해 보냈다. 네가 구한 모두가 감사 편지에 서명했다고. 긴 편지다.",
          "Stationschef Harlan stuurt dit via het hulpbureau: iedereen die je redde heeft het bedankbriefje getekend. Het is een lang briefje.",
          "Szef stacji Harlan przesyła to przez biuro pomocy: wszyscy, których uratowałeś, podpisali liścik z podziękowaniem. Długi liścik.",
          "O chefe da estação Harlan manda isto pelo escritório de socorro: todos que você salvou assinaram o bilhete de agradecimento. É um bilhete longo.",
          "Начальник станции Харлан передаёт через спасательное бюро: все, кого ты спас, подписали благодарственную записку. Длинную записку.",
          "站长哈兰通过救援办公室转来这个：你救下的每个人都在感谢信上签了名。那是一封很长的信。")

ST = "{st}"
JUMP = (-120000, 20000, 300000)
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": HAR, "offer": offer,
    "stations": [20, 21, 23, 24, 40, 41, 42, 43, 44, 55, 56, 57],
    "players": [1, 6], "takers": "any", "chance": 20, "reward": 45000, "startsWhen": "rank >= 5",
    "variables": [{"name": n, "value": 0} for n in ["st", "batch", "out", "lost", "flying", "sunk"]],
    "steps": [
        setv("st", "missionstation"),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Four batches of two shuttles (Nivelian hull 20) fly from the station to the jump point; Vossk fighters each batch; the battleship (vossk_battleship type) stands off and can be sunk for a bonus."},
        {"type": "spawntype", "who": "@r[orbit={st}]", "npc": "vossk_battleship", "name": "Siege Battleship", "at": "90000 25000 260000"},
        {"type": "music", "track": "battle"},
        radio("vossk male Commander Hsarr", v_bomb),
        iff("players >= 2", [radio(HAR, r_role1, "@a[role=1]"), radio(HAR, r_role2, "@a[role=!1]")]),
        {"type": "waypoint", "station": ST, "at": " ".join(map(str, JUMP))},
        {"type": "every", "seconds": 2, "steps": [
            # a batch in flight: arrived (jumps), or lost
            iff(f"flying == 1 and alive(Shuttle) > 0 and {near('Shuttle', *JUMP, 6000)}", [
                setv("out", "out + alive(Shuttle)"), setv("flying", 0),
                {"type": "shipaction", "ship": "Shuttle", "action": "jump"},
                {"type": "points", "who": "@a[role=1]", "amount": 1},
                {"type": "objective", "text": o_cover, "station": ST},
            ]),
            iff("flying == 1 and alive(Shuttle) == 0", [setv("flying", 0), {"type": "objective", "text": o_cover, "station": ST}]),
            iff("sunk == 0 and alive(Siege Battleship) == 0", [setv("sunk", 1), {"type": "reward", "credits": "40000", "title": t_sunk},
                                                              {"type": "points", "who": "@alive[orbit={st}]", "amount": 5}]),
        ]},
        {"type": "repeat", "count": 4, "as": "batch", "steps": [
            radio(HAR, r_batch),
            {"type": "spawn", "who": "@r[orbit={st}]", "ship": 20, "count": 2, "race": "terran", "behaviour": "friendly", "name": "Shuttle",
             "at": "2000 1000 12000", "hull": "1.5 + 0.4 * (players - 1)"},
            {"type": "wait", "seconds": 2},
            setv("flying", 1),
            {"type": "shiproute", "ship": "Shuttle", "route": "station 2000 1000 12000 / station -50000 10000 150000 / station " + " ".join(map(str, JUMP)), "speed": 1.1, "then": "hold"},
            {"type": "objective", "text": o_cover, "station": ST},
            {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 9, "count": "1 + floor(batch / 2)", "race": "vossk", "behaviour": "enemy", "name": "Raider",
             "at": "40000 15000 200000"},
            {"type": "wait", "seconds": 2},
            {"type": "shipattack", "ship": "Raider", "target": "ship Shuttle"},
            {"type": "waituntil", "condition": "flying == 0"},
            # the shuttles lost in this batch: two less those that got out since the last count
            setv("lost", f"batch * 2 - out"),
            {"type": "objective", "text": o_cover, "station": ST},
            {"type": "wait", "seconds": 8},
        ]},
        {"type": "checkpoint", "name": "evacuated"},
        radio(HAR, r_done),
        iff("alive(Siege Battleship) > 0", [
            setv("sunk", 2),   # scripted departure is not a kill
            {"type": "shipaction", "ship": "Siege Battleship", "action": "jump"},
        ]),
        {"type": "reward", "credits": "out * 9000", "title": t_saved},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_jump},
        dialog((HAR, d_end)),
        {"type": "standing", "race": "terran", "amount": "out"},
        {"type": "complete"},
    ],
}
write("evacuation", mission, sys.argv[1])
