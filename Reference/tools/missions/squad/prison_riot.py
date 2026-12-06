# Writes Resources/GoF2Base/events/prison_riot.gof2mission.bytes: python -I prison_riot.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

WAR = "terran female Warden Ruiz"
BRK = "pirate male Ringleader Brick"

title = L("Prison Riot", "تمرد السجن", "Gefängnisrevolte", "Motín en la prisión", "Mutinerie à la prison", "जेल में दंगा", "Rivolta in prigione",
          "監獄暴動", "교도소 폭동", "Gevangenisopstand", "Bunt w więzieniu", "Motim na prisão", "Тюремный бунт", "监狱暴动")
offer = L(
    "The convicts on our prison barge took the guard hangar and stole its fighters. I'm stuck outside in a shuttle with the barge's command codes. Get me back to the station alive and help my guards round up the runaways. Bring a squad: there are a lot of them.",
    "استولى السجناء على حظيرة الحراس في بارجة السجن وسرقوا مقاتلاتها. أنا عالقة في الخارج داخل مكوك ومعي رموز قيادة البارجة. أعدني إلى المحطة حية وساعد حراسي على جمع الهاربين. أحضر سربًا: إنهم كثيرون.",
    "Die Häftlinge auf unserem Gefängnisschiff haben den Wachhangar besetzt und seine Jäger gestohlen. Ich hänge draußen in einem Shuttle mit den Kommandocodes des Schiffs fest. Bring mich lebend zur Station zurück und hilf meinen Wachen, die Flüchtigen einzufangen. Bring eine Staffel mit: Es sind viele.",
    "Los presos de nuestra barcaza prisión tomaron el hangar de guardia y robaron sus cazas. Estoy atrapada fuera en una lanzadera con los códigos de mando de la barcaza. Llévame viva a la estación y ayuda a mis guardias a atrapar a los fugados. Trae un escuadrón: son muchos.",
    "Les détenus de notre barge-prison ont pris le hangar des gardes et volé ses chasseurs. Je suis coincée dehors dans une navette avec les codes de commande de la barge. Ramène-moi vivante à la station et aide mes gardes à rattraper les évadés. Amène un escadron : ils sont nombreux.",
    "हमारे जेल-बजरे के क़ैदियों ने पहरेदारों का हैंगर क़ब्ज़ा लिया और उसके लड़ाकू चुरा लिए। मैं बजरे के कमांड कोड लिए बाहर एक शटल में फँसी हूँ। मुझे ज़िंदा स्टेशन तक पहुँचाओ और मेरे पहरेदारों को भगोड़े पकड़ने में मदद करो। स्क्वॉड लाओ: वे बहुत सारे हैं।",
    "I detenuti della nostra chiatta prigione hanno preso l'hangar delle guardie e rubato i caccia. Sono bloccata fuori in una navetta con i codici di comando della chiatta. Riportami viva alla stazione e aiuta le mie guardie a riprendere i fuggitivi. Porta una squadriglia: sono tanti.",
    "監獄艀の囚人が看守用ハンガーを占拠し、戦闘機を盗んだ。私は艀の指揮コードを持ったまま、外のシャトルで立ち往生している。生きてステーションまで送り届け、看守たちの脱走者狩りを手伝ってくれ。部隊を連れてきて。数が多い。",
    "우리 교도소 바지선의 죄수들이 경비 격납고를 장악하고 전투기를 훔쳤다. 나는 바지선 지휘 코드를 가진 채 바깥 셔틀에 갇혀 있다. 나를 살려서 정거장까지 데려가고, 경비대가 탈주범을 잡는 걸 도와라. 편대를 데려와라. 수가 많다.",
    "De gevangenen op onze gevangenisschuit hebben de bewakingshangar ingenomen en de jagers gestolen. Ik zit buiten vast in een shuttle met de commandocodes van de schuit. Breng me levend terug naar het station en help mijn bewakers de vluchtelingen te vangen. Neem een eskader mee: het zijn er veel.",
    "Więźniowie z naszej barki więziennej zajęli hangar strażników i ukradli myśliwce. Utknęłam na zewnątrz w wahadłowcu z kodami dowodzenia barki. Doprowadź mnie żywą do stacji i pomóż moim strażnikom złapać zbiegów. Weź eskadrę: jest ich wielu.",
    "Os presos da nossa barcaça-prisão tomaram o hangar dos guardas e roubaram os caças. Estou presa lá fora numa nave auxiliar com os códigos de comando da barcaça. Leve-me viva até a estação e ajude meus guardas a recapturar os fugitivos. Traga um esquadrão: são muitos.",
    "Заключённые с нашей тюремной баржи захватили караульный ангар и угнали истребители. Я застряла снаружи в шаттле с командными кодами баржи. Доставь меня живой на станцию и помоги охране переловить беглецов. Бери звено: их много.",
    "我们监狱驳船上的囚犯占了看守机库，偷走了里面的战机。我带着驳船的指挥代码困在外面的穿梭机里。把我活着送回空间站，再帮我的看守抓回逃犯。带上小队：他们人很多。")
o_launch = L("Launch and find the warden's shuttle", "انطلق وابحث عن مكوك آمرة السجن", "Starte und finde das Shuttle der Wärterin", "Despega y encuentra la lanzadera de la alcaide",
             "Décolle et trouve la navette de la directrice", "उड़ान भरो और वार्डन की शटल ढूँढो", "Decolla e trova la navetta della direttrice", "発進して所長のシャトルを探せ",
             "출격해서 교도소장의 셔틀을 찾아라", "Vertrek en vind de shuttle van de directeur", "Wystartuj i znajdź wahadłowiec naczelniczki", "Decole e encontre a nave da diretora",
             "Взлетай и найди шаттл начальницы", "起飞寻找典狱长的穿梭机")
o_bring = L("Bring the warden's shuttle to the station", "أوصل مكوك آمرة السجن إلى المحطة", "Bring das Shuttle der Wärterin zur Station", "Lleva la lanzadera de la alcaide a la estación",
            "Amène la navette de la directrice à la station", "वार्डन की शटल को स्टेशन तक पहुँचाओ", "Porta la navetta della direttrice alla stazione", "所長のシャトルをステーションへ送り届けよ",
            "교도소장의 셔틀을 정거장까지 데려가라", "Breng de shuttle van de directeur naar het station", "Doprowadź wahadłowiec naczelniczki do stacji", "Leve a nave da diretora até a estação",
            "Доведи шаттл начальницы до станции", "把典狱长的穿梭机送到空间站")
r_hi = L("There you are! They're right behind me. Stay close.", "ها أنت ذا! إنهم خلفي مباشرة. ابقَ قريبًا.", "Da bist du ja! Sie sind direkt hinter mir. Bleib dicht dran.",
         "¡Ahí estás! Los tengo justo detrás. Quédate cerca.", "Te voilà ! Ils sont juste derrière moi. Reste près.", "आ गए तुम! वे ठीक मेरे पीछे हैं। पास रहो।",
         "Eccoti! Ce li ho proprio dietro. Stammi vicino.", "来てくれた！すぐ後ろにいる。離れないで。", "왔구나! 바로 뒤에 있어. 가까이 붙어.",
         "Daar ben je! Ze zitten vlak achter me. Blijf dichtbij.", "Jesteś! Są tuż za mną. Trzymaj się blisko.", "Aí está você! Eles estão bem atrás de mim. Fique perto.",
         "Вот и ты! Они прямо за мной. Держись рядом.", "你来了！他们就在我后面。跟紧点。")
p_1 = L("There's the warden! Whoever gets her codes runs this orbit!", "ها هي الآمرة! من يحصل على رموزها يحكم هذا المدار!",
        "Da ist die Wärterin! Wer ihre Codes kriegt, beherrscht den Orbit!", "¡Ahí está la alcaide! ¡Quien tenga sus códigos manda en esta órbita!",
        "Voilà la directrice ! Celui qui a ses codes tient cette orbite !", "वह रही वार्डन! जिसके हाथ उसके कोड लगे, वही इस कक्षा का राजा!",
        "Ecco la direttrice! Chi prende i suoi codici comanda quest'orbita!", "所長だ！あいつのコードを取った奴がこの軌道の王だ！",
        "교도소장이다! 그 여자 코드를 손에 넣는 놈이 이 궤도를 차지한다!", "Daar is de directeur! Wie haar codes heeft, heerst over deze baan!",
        "Tam jest naczelniczka! Kto zdobędzie jej kody, rządzi tą orbitą!", "Lá está a diretora! Quem pegar os códigos dela manda nesta órbita!",
        "Вот начальница! У кого её коды — тот хозяин орбиты!", "典狱长在那儿！谁拿到她的代码谁就是这条轨道的老大！")
f_warden = L("The warden's shuttle was destroyed.", "دُمّر مكوك آمرة السجن.", "Das Shuttle der Wärterin wurde zerstört.", "La lanzadera de la alcaide fue destruida.",
             "La navette de la directrice a été détruite.", "वार्डन की शटल नष्ट हो गई।", "La navetta della direttrice è stata distrutta.", "所長のシャトルが撃墜された。",
             "교도소장의 셔틀이 파괴되었다.", "De shuttle van de directeur is vernietigd.", "Wahadłowiec naczelniczki został zniszczony.", "A nave da diretora foi destruída.",
             "Шаттл начальницы уничтожен.", "典狱长的穿梭机被摧毁了。")
r_safe = L("I'm in. Codes are working: the barge is ours again. Now let's get the rest of them.", "دخلت. الرموز تعمل: البارجة لنا من جديد. الآن لنمسك بالبقية.",
           "Ich bin drin. Die Codes funktionieren: Das Schiff gehört wieder uns. Jetzt holen wir uns den Rest.", "Estoy dentro. Los códigos funcionan: la barcaza vuelve a ser nuestra. Ahora a por los demás.",
           "Je suis à l'intérieur. Les codes marchent : la barge est de nouveau à nous. Maintenant, allons chercher les autres.", "मैं अंदर हूँ। कोड काम कर रहे हैं: बजरा फिर हमारा है। अब बाकियों को पकड़ते हैं।",
           "Sono dentro. I codici funzionano: la chiatta è di nuovo nostra. Ora prendiamo gli altri.", "中に入った。コードは有効、艀は取り戻した。さあ、残りを捕まえよう。",
           "들어왔다. 코드가 먹힌다. 바지선은 다시 우리 거다. 이제 나머지를 잡자.", "Ik ben binnen. De codes werken: de schuit is weer van ons. Nu de rest nog.",
           "Jestem w środku. Kody działają: barka znów jest nasza. Teraz złapmy resztę.", "Entrei. Os códigos funcionam: a barcaça é nossa de novo. Agora vamos pegar o resto.",
           "Я внутри. Коды работают: баржа снова наша. Теперь возьмём остальных.", "我进来了。代码管用：驳船又是我们的了。现在去抓剩下的。")
o_round = L("Stop the escaped convicts ({left} left)", "أوقف السجناء الهاربين (بقي {left})", "Halte die entflohenen Häftlinge auf (noch {left})", "Detén a los presos fugados (quedan {left})",
            "Arrête les détenus évadés ({left} restants)", "भागे क़ैदियों को रोको ({left} बचे)", "Ferma i detenuti evasi (ne restano {left})", "脱走した囚人を止めよ（残り{left}）",
            "탈주한 죄수를 막아라 (남은 수 {left})", "Stop de ontsnapte gevangenen (nog {left})", "Zatrzymaj zbiegłych więźniów (zostało {left})", "Detenha os presos fugitivos (restam {left})",
            "Останови беглых заключённых (осталось {left})", "拦住逃跑的囚犯（剩余{left}）")
b_1 = L("Alright, alright! We give up! Don't shoot!", "حسنًا، حسنًا! نستسلم! لا تطلقوا النار!", "Schon gut, schon gut! Wir geben auf! Nicht schießen!", "¡Vale, vale! ¡Nos rendimos! ¡No disparéis!",
        "D'accord, d'accord ! On se rend ! Ne tirez pas !", "ठीक है, ठीक है! हम हार मानते हैं! गोली मत चलाओ!", "Va bene, va bene! Ci arrendiamo! Non sparate!", "わかった、わかった！降参だ！撃つな！",
        "알았어, 알았어! 항복한다! 쏘지 마!", "Oké, oké! We geven ons over! Niet schieten!", "Dobra, dobra! Poddajemy się! Nie strzelać!", "Tá bom, tá bom! A gente se rende! Não atirem!",
        "Ладно, ладно! Сдаёмся! Не стреляйте!", "好了好了！我们投降！别开枪！")
q = L("The ringleader's wing surrenders. Take them in alive, or finish them for the bounty?", "جناح زعيم التمرد يستسلم. هل تقبض عليهم أحياء أم تقضي عليهم من أجل المكافأة؟",
      "Der Trupp des Rädelsführers ergibt sich. Lebend festnehmen oder für das Kopfgeld erledigen?", "El grupo del cabecilla se rinde. ¿Los entregas vivos o los liquidas por la recompensa?",
      "L'escadrille du meneur se rend. Les ramener vivants, ou les achever pour la prime ?", "सरगना का दस्ता हार मान रहा है। उन्हें ज़िंदा पकड़ें, या इनाम के लिए ख़त्म कर दें?",
      "La squadra del capobanda si arrende. Prenderli vivi o finirli per la taglia?", "首謀者の一団が降伏した。生け捕りにするか、賞金のために始末するか？",
      "주동자 편대가 항복했다. 산 채로 데려갈까, 현상금을 위해 끝장낼까?", "Het groepje van de leider geeft zich over. Levend inrekenen of afmaken voor de premie?",
      "Grupa prowodyra się poddaje. Wziąć ich żywcem czy dobić dla nagrody?", "O grupo do líder se rende. Levá-los vivos ou acabar com eles pela recompensa?",
      "Звено главаря сдаётся. Взять живыми или добить ради награды?", "头目那一伙投降了。活捉他们，还是为了赏金干掉？")
a_alive = L("Take them in", "اقبض عليهم", "Festnehmen", "Entregarlos", "Les ramener", "पकड़ लो", "Prenderli", "生け捕りにする", "데려간다", "Inrekenen", "Wziąć żywcem", "Levá-los", "Взять живыми", "活捉")
a_bounty = L("Finish them", "اقضِ عليهم", "Erledigen", "Liquidarlos", "Les achever", "ख़त्म कर दो", "Finirli", "始末する", "끝장낸다", "Afmaken", "Dobić", "Acabar com eles", "Добить", "干掉")
d_alive = L("They'll stand trial. That's how it should be. The prison board will hear about your restraint.", "سيُحاكمون. هكذا يجب أن يكون. سيسمع مجلس السجن عن ضبط نفسك.",
            "Sie kommen vor Gericht. So soll es sein. Die Gefängnisbehörde wird von deiner Zurückhaltung hören.", "Irán a juicio. Así debe ser. La junta penitenciaria sabrá de tu contención.",
            "Ils seront jugés. C'est comme ça que ça doit être. Le conseil pénitentiaire saura ta retenue.", "उन पर मुक़दमा चलेगा। ऐसा ही होना चाहिए। जेल बोर्ड तक तुम्हारे संयम की बात पहुँचेगी।",
            "Andranno a processo. È così che deve essere. Il consiglio carcerario saprà della tua moderazione.", "彼らは裁判を受ける。それが筋だ。刑務委員会にはあなたの自制を伝えておく。",
            "그들은 재판을 받을 거다. 그래야 맞지. 교정위원회에 네 절제를 알리겠다.", "Ze krijgen een proces. Zo hoort het. De gevangenisraad zal van je terughoudendheid horen.",
            "Staną przed sądem. Tak powinno być. Rada więzienna usłyszy o twojej powściągliwości.", "Eles vão a julgamento. É assim que deve ser. O conselho penitenciário vai saber da sua contenção.",
            "Их будут судить. Так и должно быть. Тюремный совет узнает о твоей выдержке.", "他们会受审。本该如此。监狱委员会会知道你的克制。")
d_bounty = L("Dead or alive, the bounty pays the same. I didn't see anything.", "حيًا أو ميتًا، المكافأة نفسها. لم أرَ شيئًا.", "Tot oder lebendig, das Kopfgeld ist dasselbe. Ich habe nichts gesehen.",
             "Vivos o muertos, la recompensa es la misma. Yo no he visto nada.", "Morts ou vifs, la prime est la même. Je n'ai rien vu.", "ज़िंदा या मुर्दा, इनाम उतना ही है। मैंने कुछ नहीं देखा।",
             "Vivi o morti, la taglia è la stessa. Io non ho visto niente.", "生死を問わず賞金は同じだ。私は何も見ていない。", "살았든 죽었든 현상금은 똑같다. 난 아무것도 못 봤다.",
             "Dood of levend, de premie is dezelfde. Ik heb niets gezien.", "Żywi czy martwi, nagroda ta sama. Niczego nie widziałam.", "Vivos ou mortos, a recompensa é a mesma. Eu não vi nada.",
             "Живыми или мёртвыми — награда та же. Я ничего не видела.", "死活都一样拿赏金。我什么都没看见。")
t_bounty = L("The convicts' bounty", "مكافأة السجناء", "Das Kopfgeld der Häftlinge", "La recompensa por los presos", "La prime des détenus", "क़ैदियों का इनाम",
             "La taglia dei detenuti", "囚人の賞金", "죄수 현상금", "De premie op de gevangenen", "Nagroda za więźniów", "A recompensa dos presos", "Награда за заключённых", "囚犯的赏金")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")

ST = "{st}"
convicts = lambda count, at: {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 2, "count": count, "race": "pirate", "behaviour": "enemy", "name": "Convict", "at": at}
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": WAR, "offer": offer,
    "stations": [70, 71, 72, 73, 74, 75, 76, 77, 79],
    "players": [1, 6], "takers": "any", "chance": 20, "reward": 45000, "startsWhen": "rank >= 3",
    "variables": [{"name": n, "value": 0} for n in ["st", "guard", "left"]],
    "steps": [
        setv("st", "missionstation"),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "The warden's shuttle comes in from the far side with convicts after it; once docked, the rest of the runaways and the ringleader's wing; the ringleader's surrender is a vote."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 20, "count": 1, "race": "terran", "behaviour": "friendly", "name": "Warden", "at": "80000 10000 240000",
         "hull": "2 + 0.5 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        setv("guard", 1),
        {"type": "every", "seconds": 2, "steps": [iff("guard == 1 and alive(Warden) == 0", [setv("guard", 0), {"type": "fail", "title": f_warden}])]},
        {"type": "shiproute", "ship": "Warden", "route": "station 80000 10000 240000 / station 40000 5000 120000 / station 3000 0 15000", "speed": 0.9, "then": "hold"},
        {"type": "waypoint", "station": ST, "at": "80000 10000 240000"},
        {"type": "objective", "text": o_bring, "station": ST},
        radio(WAR, r_hi),
        {"type": "music", "track": "battle"},
        {"type": "parallel", "steps": [
            {"type": "wait", "seconds": 10},
            radio("pirate", p_1),
            convicts("2 + floor(players / 2)", "130000 20000 300000"),
            {"type": "wait", "seconds": 2},
            {"type": "shipattack", "ship": "Convict", "target": "ship Warden"},
            {"type": "wait", "seconds": 40},
            convicts("1 + floor(players / 2)", "100000 -20000 330000"),
            {"type": "wait", "seconds": 2},
            {"type": "shipattack", "ship": "Convict", "target": "ship Warden"},
        ]},
        {"type": "waituntil", "condition": near("Warden", 3000, 0, 15000, 4000)},
        setv("guard", 0),
        {"type": "shipaction", "ship": "Warden", "action": "dock"},
        {"type": "points", "who": "@a[role=1]", "amount": 3},
        radio(WAR, r_safe),
        {"type": "checkpoint", "name": "warden_safe"},
        convicts("2 + players", "-90000 15000 200000"),
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 23, "count": 1, "race": "pirate", "behaviour": "enemy", "name": "Brick", "at": "-110000 20000 230000",
         "hull": "2 + 0.5 * (players - 1)"},
        {"type": "waypoint", "station": ST, "at": "-90000 15000 200000"},
        {"type": "wait", "seconds": 3},
        setv("left", "alive(Convict)"),
        {"type": "objective", "text": o_round, "station": ST},
        {"type": "every", "seconds": 3, "steps": [iff("alive(Convict) != left", [setv("left", "alive(Convict)"), {"type": "objective", "text": o_round, "station": ST}])]},
        {"type": "waituntil", "condition": "alive(Convict) == 0 or time > 1500"},
        {"type": "waypoint", "station": ST, "at": ""},
        iff("alive(Brick) > 0", [
            {"type": "shipaction", "ship": "Brick", "action": "hold"},
            radio(BRK, b_1),
            {"type": "vote", "speaker": WAR, "question": q, "seconds": 25, "answers": [
                {"text": a_alive, "steps": [{"type": "shipaction", "ship": "Brick", "action": "dock"}, {"type": "standing", "race": "terran", "amount": 10}, dialog((WAR, d_alive))]},
                {"text": a_bounty, "steps": [{"type": "shipaction", "ship": "Brick", "action": "remove"}, {"type": "reward", "credits": "25000", "title": t_bounty},
                                             dialog((WAR, d_bounty))]},
            ], "none": [{"type": "shipaction", "ship": "Brick", "action": "dock"}, dialog((WAR, d_alive))]},
        ]),
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        {"type": "complete"},
    ],
}
write("prison_riot", mission, sys.argv[1])
