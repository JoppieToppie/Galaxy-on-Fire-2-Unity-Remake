# Writes Resources/GoF2Base/events/ambush_alley.gof2mission.bytes: python -I ambush_alley.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

VEY = "terran male Lieutenant Vey"
GUT = "pirate male Gutter King"

title = L("Ambush Alley", "زقاق الكمين", "Hinterhaltsgasse", "Callejón de la emboscada", "L'allée du guet-apens", "घात की गली", "Vicolo dell'imboscata",
          "待ち伏せ小路", "매복 골목", "Hinderlaagsteeg", "Zaułek zasadzki", "Beco da emboscada", "Аллея засады", "伏击巷")
offer = L(
    "The Gutter King's raiders hit every freighter on this lane. So we're giving them one: an empty hull full of nothing, and a Navy wing waiting out of sight. Keep the decoy alive until the raiders commit, then we close the trap. The King comes for anyone who ruins his day.",
    "مغيرو ملك المجاري يضربون كل سفينة شحن على هذا الممر. لذا سنعطيهم واحدة: هيكل فارغ لا يحمل شيئًا، وجناح من البحرية ينتظر بعيدًا عن الأنظار. أبقِ الطُعم حيًا حتى يلتزم المغيرون، ثم نغلق الفخ. الملك يأتي بنفسه لمن يفسد يومه.",
    "Die Plünderer des Gossenkönigs überfallen jeden Frachter auf dieser Route. Also geben wir ihnen einen: einen leeren Rumpf voller Nichts und einen Flottenverband, der außer Sicht wartet. Halte den Köder am Leben, bis die Plünderer sich festlegen, dann schließen wir die Falle. Der König kommt persönlich zu jedem, der ihm den Tag verdirbt.",
    "Los asaltantes del Rey de las Cloacas atacan a todo carguero de esta ruta. Así que les daremos uno: un casco vacío lleno de nada y un ala de la Armada esperando fuera de vista. Mantén vivo el señuelo hasta que los asaltantes se lancen, y cerraremos la trampa. El Rey viene en persona a por quien le estropee el día.",
    "Les pillards du Roi des Égouts frappent chaque cargo de cette route. Alors on va leur en offrir un : une coque vide remplie de rien, et une escadrille de la Marine qui attend hors de vue. Garde le leurre en vie jusqu'à ce que les pillards s'engagent, puis on referme le piège. Le Roi vient en personne pour quiconque gâche sa journée.",
    "गटर किंग के लुटेरे इस रास्ते के हर मालवाहक पर हमला करते हैं। तो हम उन्हें एक देंगे: ख़ाली ढाँचा जिसमें कुछ नहीं, और नज़रों से दूर इंतज़ार करता नौसेना का दस्ता। लुटेरों के पूरी तरह टूट पड़ने तक चारे को ज़िंदा रखो, फिर हम जाल बंद करेंगे। जो उसका दिन बिगाड़े, किंग ख़ुद उसके पीछे आता है।",
    "I predoni del Re delle Fogne colpiscono ogni cargo su questa rotta. Quindi gliene diamo uno: uno scafo vuoto pieno di niente, e una squadriglia della Marina che aspetta fuori vista. Tieni in vita l'esca finché i predoni non si impegnano, poi chiudiamo la trappola. Il Re viene di persona per chi gli rovina la giornata.",
    "ドブの王の襲撃者はこの航路の貨物船を片っ端から襲う。だから一隻くれてやる。中身は空っぽの船体と、見えない所で待つ海軍の編隊だ。襲撃者が食いつくまで囮を生かせ。それから罠を閉じる。王は自分の邪魔をした奴のところへ自ら来る。",
    "시궁창 왕의 약탈자들이 이 항로의 화물선을 모조리 털고 있다. 그래서 하나 던져준다. 아무것도 없는 빈 선체, 그리고 보이지 않는 곳에서 기다리는 해군 편대. 약탈자들이 완전히 달려들 때까지 미끼를 살려둬라. 그다음 덫을 닫는다. 왕은 자기 하루를 망친 자에게 직접 온다.",
    "De rovers van de Gootkoning overvallen elk vrachtschip op deze route. Dus geven we ze er één: een lege romp vol niks, en een vlooteskader dat uit het zicht wacht. Houd het lokaas in leven tot de rovers toehappen, dan sluiten we de val. De Koning komt zelf voor iedereen die zijn dag verpest.",
    "Najeźdźcy Króla Rynsztoka atakują każdy frachtowiec na tym szlaku. Więc damy im jeden: pusty kadłub pełen niczego i eskadrę floty czekającą poza zasięgiem wzroku. Utrzymaj przynętę przy życiu, aż najeźdźcy się zaangażują, wtedy zamkniemy pułapkę. Król przylatuje osobiście do każdego, kto mu zepsuje dzień.",
    "Os saqueadores do Rei do Esgoto atacam todo cargueiro desta rota. Então vamos dar um a eles: um casco vazio cheio de nada, e uma ala da Marinha esperando fora de vista. Mantenha a isca viva até os saqueadores se comprometerem, então fechamos a armadilha. O Rei vem pessoalmente atrás de quem estraga o dia dele.",
    "Налётчики Короля Сточных Канав грабят каждый грузовик на этой трассе. Так дадим им один: пустой корпус, набитый ничем, и звено флота, ждущее вне поля зрения. Держи приманку живой, пока налётчики не втянутся, а потом захлопнем ловушку. Король лично приходит за тем, кто испортил ему день.",
    "阴沟之王的劫掠者把这条航道上的货船挨个抢了个遍。所以我们送他们一艘：一个什么都没装的空壳，再加上一支埋伏在视线外的海军编队。在劫掠者全部扑上来之前保住诱饵，然后我们收网。谁坏了他的好事，阴沟之王就亲自找上门。")
o_launch = L("Launch and join the decoy", "انطلق وانضم إلى الطُعم", "Starte und schließ dich dem Köder an", "Despega y únete al señuelo", "Décolle et rejoins le leurre",
             "उड़ान भरो और चारे के साथ जुड़ो", "Decolla e unisciti all'esca", "発進して囮に合流せよ", "출격해서 미끼와 합류하라", "Vertrek en sluit aan bij het lokaas",
             "Wystartuj i dołącz do przynęty", "Decole e junte-se à isca", "Взлетай и присоединяйся к приманке", "起飞与诱饵会合")
o_bait = L("Keep the decoy alive until the trap closes", "أبقِ الطُعم حيًا حتى ينغلق الفخ", "Halte den Köder am Leben, bis die Falle zuschnappt", "Mantén vivo el señuelo hasta que se cierre la trampa",
           "Garde le leurre en vie jusqu'à ce que le piège se referme", "जाल बंद होने तक चारे को ज़िंदा रखो", "Tieni in vita l'esca finché la trappola non si chiude", "罠が閉じるまで囮を守れ",
           "덫이 닫힐 때까지 미끼를 살려둬라", "Houd het lokaas in leven tot de val dichtklapt", "Utrzymaj przynętę przy życiu, aż pułapka się zamknie", "Mantenha a isca viva até a armadilha fechar",
           "Держи приманку живой, пока не захлопнется ловушка", "在陷阱收网前保住诱饵")
t_trap = L("Trap", "الفخ", "Falle", "Trampa", "Piège", "जाल", "Trappola", "罠", "덫", "Val", "Pułapka", "Armadilha", "Ловушка", "陷阱")
r_role1 = L("You fly as the decoy's escort. Look nervous.", "أنت تطير مرافقًا للطُعم. تظاهر بالتوتر.", "Du fliegst als Eskorte des Köders. Wirk nervös.",
            "Tú vuelas como escolta del señuelo. Parece nervioso.", "Toi, tu fais l'escorte du leurre. Aie l'air nerveux.", "तुम चारे के रक्षक बनकर उड़ो। घबराए हुए दिखो।",
            "Tu voli come scorta dell'esca. Sembra nervoso.", "お前は囮の護衛役だ。びくついて見せろ。", "너는 미끼 호위로 날아라. 긴장한 척해.",
            "Jij vliegt als escorte van het lokaas. Kijk zenuwachtig.", "Ty lecisz jako eskorta przynęty. Udawaj zdenerwowanego.", "Você voa como escolta da isca. Pareça nervoso.",
            "Ты летишь эскортом приманки. Изображай нервы.", "你扮成诱饵的护航。装得紧张点。")
r_role2 = L("The rest of you, hang back and pick off anything that gets too close to the decoy.", "أما البقية فابقوا في الخلف واصطادوا كل ما يقترب كثيرًا من الطُعم.",
            "Der Rest hält Abstand und holt alles runter, was dem Köder zu nahe kommt.", "Los demás, quedaos atrás y derribad lo que se acerque demasiado al señuelo.",
            "Les autres, restez en retrait et abattez tout ce qui s'approche trop du leurre.", "बाकी सब पीछे रहो और जो चारे के बहुत पास आए, उसे गिरा दो।",
            "Voi altri, state indietro e abbattete qualunque cosa si avvicini troppo all'esca.", "残りは後方に控えて、囮に近づきすぎた奴を落とせ。",
            "나머지는 뒤에 빠져서 미끼에 너무 붙는 놈을 떨어뜨려라.", "De rest blijft achter en schiet alles neer wat te dicht bij het lokaas komt.",
            "Reszta trzyma się z tyłu i zdejmuje wszystko, co podleci za blisko przynęty.", "O resto fica para trás e derruba o que chegar perto demais da isca.",
            "Остальные держатся позади и сбивают всё, что подберётся к приманке слишком близко.", "其余人在后面待命，干掉靠诱饵太近的东西。")
p_1 = L("Lone freighter, one escort. Easy money!", "سفينة شحن وحيدة ومرافق واحد. مال سهل!", "Einsamer Frachter, eine Eskorte. Leichtes Geld!", "Carguero solitario, una escolta. ¡Dinero fácil!",
        "Cargo isolé, une escorte. De l'argent facile !", "अकेला मालवाहक, एक रक्षक। आसान कमाई!", "Cargo solitario, una scorta. Soldi facili!", "一隻きりの貨物船に護衛一機。楽な稼ぎだ！",
        "외로운 화물선에 호위 하나. 쉬운 돈이다!", "Eenzaam vrachtschip, één escorte. Makkelijk geld!", "Samotny frachtowiec, jedna eskorta. Łatwa kasa!", "Cargueiro sozinho, uma escolta. Dinheiro fácil!",
        "Одинокий грузовик, один эскорт. Лёгкие деньги!", "落单的货船，就一个护航。白捡的钱！")
f_decoy = L("The decoy was destroyed before the trap could close.", "دُمّر الطُعم قبل أن ينغلق الفخ.", "Der Köder wurde zerstört, bevor die Falle zuschnappen konnte.",
            "El señuelo fue destruido antes de que se cerrara la trampa.", "Le leurre a été détruit avant que le piège se referme.", "जाल बंद होने से पहले चारा नष्ट हो गया।",
            "L'esca è stata distrutta prima che la trappola si chiudesse.", "罠が閉じる前に囮が撃沈された。", "덫이 닫히기 전에 미끼가 파괴되었다.",
            "Het lokaas werd vernietigd voordat de val kon dichtklappen.", "Przynęta została zniszczona, zanim pułapka się zamknęła.", "A isca foi destruída antes de a armadilha fechar.",
            "Приманку уничтожили до того, как захлопнулась ловушка.", "陷阱还没收网，诱饵就被摧毁了。")
r_trap = L("They're committed! Navy wing, close the trap!", "لقد التزموا! جناح البحرية، أغلقوا الفخ!", "Sie haben angebissen! Flottenverband, Falle zu!",
           "¡Se han lanzado! ¡Ala de la Armada, cerrad la trampa!", "Ils sont engagés ! Escadrille de la Marine, refermez le piège !", "वे फँस गए! नौसेना दस्ता, जाल बंद करो!",
           "Si sono impegnati! Squadriglia della Marina, chiudete la trappola!", "食いついた！海軍編隊、罠を閉じろ！", "걸려들었다! 해군 편대, 덫을 닫아라!",
           "Ze hebben toegehapt! Vlooteskader, val dicht!", "Złapali przynętę! Eskadra floty, zamknąć pułapkę!", "Eles morderam a isca! Ala da Marinha, fechem a armadilha!",
           "Клюнули! Звено флота, захлопнуть ловушку!", "他们上钩了！海军编队，收网！")
g_1 = L("A trap? On MY lane? Nobody makes a fool of the King!", "فخ؟ على ممري أنا؟ لا أحد يسخر من الملك!", "Eine Falle? Auf MEINER Route? Niemand macht den König zum Narren!",
        "¿Una trampa? ¿En MI ruta? ¡Nadie se burla del Rey!", "Un piège ? Sur MA route ? Personne ne se moque du Roi !", "जाल? मेरे रास्ते पर? किंग का मज़ाक कोई नहीं उड़ाता!",
        "Una trappola? Sulla MIA rotta? Nessuno prende in giro il Re!", "罠だと？俺の航路でか？王をコケにする奴は許さねえ！", "덫이라고? 내 항로에서? 아무도 왕을 우습게 못 본다!",
        "Een val? Op MIJN route? Niemand zet de Koning voor gek!", "Pułapka? Na MOIM szlaku? Nikt nie robi z Króla głupca!", "Uma armadilha? Na MINHA rota? Ninguém faz o Rei de bobo!",
        "Ловушка? На МОЕЙ трассе? Никто не выставит Короля дураком!", "陷阱？在我的航道上？没人能耍我这个王！")
o_king = L("Destroy the Gutter King", "دمّر ملك المجاري", "Zerstöre den Gossenkönig", "Destruye al Rey de las Cloacas", "Détruis le Roi des Égouts", "गटर किंग को नष्ट करो",
           "Distruggi il Re delle Fogne", "ドブの王を撃破せよ", "시궁창 왕을 파괴하라", "Vernietig de Gootkoning", "Zniszcz Króla Rynsztoka", "Destrua o Rei do Esgoto",
           "Уничтожь Короля Сточных Канав", "摧毁阴沟之王")
r_done = L("The King is dead. Long live the quiet lane. Come on in, pilot.", "مات الملك. يحيا الممر الهادئ. تعال أيها الطيار.", "Der König ist tot. Es lebe die ruhige Route. Komm rein, Pilot.",
           "El Rey ha muerto. Larga vida a la ruta tranquila. Entra, piloto.", "Le Roi est mort. Vive la route tranquille. Rentre, pilote.", "किंग मर गया। शांत रास्ता अमर रहे। अंदर आओ, पायलट।",
           "Il Re è morto. Lunga vita alla rotta tranquilla. Rientra, pilota.", "王は死んだ。静かな航路万歳。戻ってこい、パイロット。", "왕은 죽었다. 조용한 항로 만세. 들어와라, 파일럿.",
           "De Koning is dood. Leve de rustige route. Kom binnen, piloot.", "Król nie żyje. Niech żyje spokojny szlak. Wracaj, pilocie.", "O Rei está morto. Viva a rota tranquila. Entre, piloto.",
           "Король мёртв. Да здравствует спокойная трасса. Заходи, пилот.", "王死了。安宁的航道万岁。回来吧，飞行员。")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")

ST = "{st}"
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": VEY, "offer": offer,
    "stations": [20, 21, 23, 24, 40, 41, 42, 43, 44, 70, 71, 72, 73, 74],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 55000, "startsWhen": "rank >= 3",
    "variables": [{"name": n, "value": 0} for n in ["st", "bait"]],
    "steps": [
        setv("st", "missionstation"),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "A decoy freighter flies slowly; the Navy wing holds out of sight. Raiders come at 20 s; after a 75 s timer the wing attacks them; then the Gutter King and his guard."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 1, "race": "terran", "behaviour": "friendly", "name": "Decoy", "at": "0 3000 40000",
         "hull": "3 + 0.75 * (players - 1)"},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 7, "count": 3, "race": "terran", "behaviour": "friendly", "name": "Navy Wing", "at": "-150000 60000 300000"},
        {"type": "wait", "seconds": 3},
        {"type": "shipaction", "ship": "Navy Wing", "action": "hold"},
        {"type": "shiproute", "ship": "Decoy", "route": "station 0 3000 40000 / station 40000 6000 140000 / station 80000 8000 240000", "speed": 0.6, "then": "hold"},
        setv("bait", 1),
        {"type": "every", "seconds": 2, "steps": [iff("bait == 1 and alive(Decoy) == 0", [setv("bait", 0), {"type": "fail", "title": f_decoy}])]},
        {"type": "objective", "text": o_bait, "station": ST},
        iff("players >= 2", [radio(VEY, r_role1, "@a[role=1]"), radio(VEY, r_role2, "@a[role=!1]")]),
        {"type": "wait", "seconds": 20},
        radio("pirate", p_1),
        {"type": "music", "track": "battle"},
        {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 2, "count": "2 + floor(players / 2)", "race": "pirate", "behaviour": "enemy", "name": "Raider", "at": "70000 -10000 60000"},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 29, "count": 1, "race": "pirate", "behaviour": "enemy", "name": "Raider", "at": "90000 -5000 90000"},
        {"type": "wait", "seconds": 2},
        {"type": "shipattack", "ship": "Raider", "target": "ship Decoy"},
        {"type": "timer", "seconds": 75, "label": t_trap},
        {"type": "wait", "seconds": 75},
        {"type": "timer", "stop": True},
        setv("bait", 0),
        {"type": "checkpoint", "name": "trap_closed"},
        radio(VEY, r_trap),
        {"type": "shipattack", "ship": "Navy Wing", "target": "ship Raider"},
        {"type": "points", "who": "@a[role=1]", "amount": 3},
        {"type": "wait", "seconds": 15},
        radio(GUT, g_1),
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 24, "count": 1, "race": "pirate", "behaviour": "enemy", "name": "Gutter King", "at": "120000 10000 200000",
         "hull": "3 + 1 * (players - 1)", "guns": 1.4},
        {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 32, "count": "1 + floor(players / 2)", "race": "pirate", "behaviour": "enemy", "name": "King's Guard",
         "at": "125000 12000 205000"},
        {"type": "wait", "seconds": 2},
        {"type": "shipattack", "ship": "Navy Wing", "target": "ship Gutter King"},
        {"type": "waypoint", "station": ST, "at": "120000 10000 200000"},
        {"type": "objective", "text": o_king, "station": ST},
        {"type": "waituntil", "condition": "alive(Gutter King) == 0"},
        {"type": "waypoint", "station": ST, "at": ""},
        radio(VEY, r_done),
        {"type": "shipaction", "ship": "Decoy", "action": "dock"},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        {"type": "standing", "race": "terran", "amount": 5},
        {"type": "complete"},
    ],
}
write("ambush_alley", mission, sys.argv[1])
