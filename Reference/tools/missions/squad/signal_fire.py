# Writes Resources/GoF2Base/events/signal_fire.gof2mission.bytes: python -I signal_fire.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

OKA = "midorian female Signal Officer Okalu"

title = L("Signal Fire", "نار الإشارة", "Signalfeuer", "Fuego de señales", "Feu de signal", "संकेत की आग", "Fuoco di segnalazione",
          "狼煙", "봉화", "Signaalvuur", "Ognisty sygnał", "Fogo de sinal", "Сигнальный огонь", "烽火")
offer = L(
    "Two relay platforms carry this orbit's distress network, and pirates want them dark before their big raid. Hold both relays for four minutes while my crews finish the upgrade. They're far apart: a squad can hold one each, alone you'll be flying between them.",
    "منصتا ترحيل تحملان شبكة الاستغاثة في هذا المدار، والقراصنة يريدونهما مطفأتين قبل غارتهم الكبرى. احمِ المنصتين أربع دقائق حتى يُنهي طاقمي الترقية. إنهما متباعدتان: السرب يحمي كل واحدة على حدة، ووحدك ستطير بينهما.",
    "Zwei Relaisplattformen tragen das Notrufnetz dieses Orbits, und Piraten wollen sie vor ihrem großen Überfall abschalten. Halte beide Relais vier Minuten, bis meine Crews das Upgrade fertig haben. Sie liegen weit auseinander: Eine Staffel hält je eins, allein fliegst du zwischen ihnen hin und her.",
    "Dos plataformas repetidoras sostienen la red de socorro de esta órbita, y los piratas las quieren apagadas antes de su gran asalto. Defiende ambas cuatro minutos mientras mis equipos terminan la mejora. Están lejos una de otra: un escuadrón defiende una cada uno; solo, irás de una a otra.",
    "Deux plateformes relais portent le réseau de détresse de cette orbite, et les pirates veulent les éteindre avant leur grand raid. Tiens les deux relais quatre minutes, le temps que mes équipes finissent la mise à niveau. Elles sont éloignées : un escadron en tient une chacun, seul tu feras la navette.",
    "दो रिले प्लेटफ़ॉर्म इस कक्षा का संकट-संकेत नेटवर्क चलाते हैं, और डाकू अपने बड़े हमले से पहले उन्हें बुझाना चाहते हैं। जब तक मेरे दल अपग्रेड पूरा करते हैं, चार मिनट दोनों रिले बचाओ। वे दूर-दूर हैं: स्क्वॉड एक-एक संभाल ले, अकेले हो तो दोनों के बीच उड़ते रहोगे।",
    "Due piattaforme relè reggono la rete di soccorso di quest'orbita, e i pirati le vogliono spente prima della loro grande incursione. Difendi entrambi i relè per quattro minuti mentre le mie squadre finiscono l'aggiornamento. Sono lontane: una squadriglia ne tiene una a testa, da solo farai la spola.",
    "この軌道の救難網は二つの中継プラットフォームが担っている。海賊は大襲撃の前にそれを潰したい。作業班が改修を終えるまでの四分間、両方を守ってくれ。距離は離れている。部隊なら一つずつ、一人なら行き来することになる。",
    "중계 플랫폼 두 곳이 이 궤도의 조난 통신망을 맡고 있는데, 해적들은 대규모 습격 전에 그걸 꺼버리려 한다. 내 작업반이 개량을 끝내는 4분 동안 두 중계기를 지켜라. 서로 멀리 떨어져 있다. 편대라면 하나씩, 혼자라면 오가며 지켜야 한다.",
    "Twee relaisplatforms dragen het noodnetwerk van deze baan, en piraten willen ze uit hebben voor hun grote overval. Houd beide relais vier minuten vast terwijl mijn ploegen de upgrade afmaken. Ze liggen ver uit elkaar: een eskader houdt er elk één, alleen vlieg je heen en weer.",
    "Dwie platformy przekaźnikowe niosą sieć alarmową tej orbity, a piraci chcą je wyłączyć przed wielkim nalotem. Utrzymaj oba przekaźniki przez cztery minuty, aż moje ekipy skończą modernizację. Są daleko od siebie: eskadra trzyma po jednym, sam będziesz latać między nimi.",
    "Duas plataformas repetidoras sustentam a rede de socorro desta órbita, e os piratas querem apagá-las antes do grande ataque. Defenda as duas por quatro minutos enquanto minhas equipes terminam a melhoria. Elas ficam longe uma da outra: um esquadrão segura uma cada, sozinho você vai voar entre elas.",
    "Две ретрансляционные платформы держат аварийную сеть этой орбиты, и пираты хотят погасить их перед большим налётом. Удержи обе четыре минуты, пока мои бригады заканчивают модернизацию. Они далеко друг от друга: звено держит по одной, в одиночку придётся мотаться между ними.",
    "两座中继平台撑着这条轨道的求救网络，海盗想在大劫掠前把它们打哑。在我的工人完成升级的四分钟里守住两座平台。它们相隔很远：小队可以各守一座，一个人就得来回飞。")
d1 = L("North relay sits above the station, South relay below it. Each wave goes for one of them. Watch which.",
       "منصة الشمال فوق المحطة، ومنصة الجنوب تحتها. كل موجة تستهدف واحدة منهما. انتبه لأيهما.",
       "Das Nordrelais liegt über der Station, das Südrelais darunter. Jede Welle greift eins davon an. Achte darauf, welches.",
       "El repetidor Norte está sobre la estación, el Sur debajo. Cada oleada va a por uno. Fíjate en cuál.",
       "Le relais Nord est au-dessus de la station, le relais Sud en dessous. Chaque vague en vise un. Regarde lequel.",
       "उत्तरी रिले स्टेशन के ऊपर है, दक्षिणी उसके नीचे। हर लहर इनमें से एक पर जाती है। देखते रहना किस पर।",
       "Il relè Nord è sopra la stazione, il relè Sud sotto. Ogni ondata punta a uno dei due. Guarda quale.",
       "北中継はステーションの上、南中継は下だ。襲撃はどちらか一方を狙ってくる。どっちか見ておけ。",
       "북쪽 중계기는 정거장 위, 남쪽은 아래에 있다. 매 파상 공격은 둘 중 하나를 노린다. 어느 쪽인지 잘 봐라.",
       "Het noordrelais ligt boven het station, het zuidrelais eronder. Elke golf gaat op een van de twee af. Let op welke.",
       "Przekaźnik Północny jest nad stacją, Południowy pod nią. Każda fala atakuje jeden z nich. Uważaj który.",
       "O repetidor Norte fica acima da estação, o Sul abaixo. Cada onda vai atrás de um deles. Fique de olho em qual.",
       "Северный ретранслятор над станцией, Южный — под ней. Каждая волна идёт на один из них. Следи, на какой.",
       "北中继在空间站上方，南中继在下方。每波攻击会扑向其中一座。注意是哪座。")
o_launch = L("Launch to defend the relays", "انطلق للدفاع عن المنصتين", "Starte zur Verteidigung der Relais", "Despega para defender los repetidores",
             "Décolle pour défendre les relais", "रिले की रक्षा के लिए उड़ान भरो", "Decolla per difendere i relè", "中継を守るため発進せよ",
             "중계기를 지키러 출격하라", "Vertrek om de relais te verdedigen", "Wystartuj, by bronić przekaźników", "Decole para defender os repetidores",
             "Взлетай на защиту ретрансляторов", "起飞保卫中继平台")
o_hold = L("Hold both relays until the upgrade is done", "احمِ المنصتين حتى تكتمل الترقية", "Halte beide Relais, bis das Upgrade fertig ist",
           "Defiende ambos repetidores hasta terminar la mejora", "Tiens les deux relais jusqu'à la fin de la mise à niveau", "अपग्रेड पूरा होने तक दोनों रिले बचाओ",
           "Difendi entrambi i relè fino alla fine dell'aggiornamento", "改修が終わるまで両方の中継を守れ", "개량이 끝날 때까지 두 중계기를 지켜라",
           "Houd beide relais tot de upgrade klaar is", "Utrzymaj oba przekaźniki do końca modernizacji", "Defenda os dois repetidores até a melhoria terminar",
           "Удержи оба ретранслятора до конца модернизации", "守住两座中继直到升级完成")
t_upgrade = L("Upgrade", "الترقية", "Upgrade", "Mejora", "Mise à niveau", "अपग्रेड", "Aggiornamento", "改修", "개량", "Upgrade", "Modernizacja",
              "Melhoria", "Модернизация", "升级")
r_north = L("North relay, you're on it.", "منصة الشمال، إنها مهمتك.", "Nordrelais, das ist deins.", "Repetidor Norte, es tuyo.", "Relais Nord, c'est pour toi.",
            "उत्तरी रिले, तुम्हारे ज़िम्मे।", "Relè Nord, tocca a te.", "北中継、お前の担当だ。", "북쪽 중계기, 네가 맡아라.", "Noordrelais, die is voor jou.",
            "Przekaźnik Północny, twój.", "Repetidor Norte, é com você.", "Северный ретранслятор — твой.", "北中继交给你。")
r_south = L("South relay, you're on it.", "منصة الجنوب، إنها مهمتك.", "Südrelais, das ist deins.", "Repetidor Sur, es tuyo.", "Relais Sud, c'est pour toi.",
            "दक्षिणी रिले, तुम्हारे ज़िम्मे।", "Relè Sud, tocca a te.", "南中継、お前の担当だ。", "남쪽 중계기, 네가 맡아라.", "Zuidrelais, die is voor jou.",
            "Przekaźnik Południowy, twój.", "Repetidor Sul, é com você.", "Южный ретранслятор — твой.", "南中继交给你。")
r_at_n = L("Raiders inbound on the North relay!", "مغيرون يتجهون نحو منصة الشمال!", "Plünderer im Anflug auf das Nordrelais!", "¡Asaltantes hacia el repetidor Norte!",
           "Pillards en approche du relais Nord !", "लुटेरे उत्तरी रिले की ओर आ रहे हैं!", "Predoni in arrivo sul relè Nord!", "北中継に襲撃者接近！", "북쪽 중계기로 약탈자 접근!",
           "Plunderaars op weg naar het noordrelais!", "Najeźdźcy lecą na przekaźnik Północny!", "Saqueadores indo para o repetidor Norte!", "Налётчики идут на Северный!",
           "劫掠者扑向北中继！")
r_at_s = L("Raiders inbound on the South relay!", "مغيرون يتجهون نحو منصة الجنوب!", "Plünderer im Anflug auf das Südrelais!", "¡Asaltantes hacia el repetidor Sur!",
           "Pillards en approche du relais Sud !", "लुटेरे दक्षिणी रिले की ओर आ रहे हैं!", "Predoni in arrivo sul relè Sud!", "南中継に襲撃者接近！", "남쪽 중계기로 약탈자 접근!",
           "Plunderaars op weg naar het zuidrelais!", "Najeźdźcy lecą na przekaźnik Południowy!", "Saqueadores indo para o repetidor Sul!", "Налётчики идут на Южный!",
           "劫掠者扑向南中继！")
r_lost_n = L("We lost the North relay! Keep the South one alive!", "خسرنا منصة الشمال! أبقِ الجنوبية حيّة!", "Das Nordrelais ist weg! Halt das Südrelais am Leben!",
             "¡Perdimos el repetidor Norte! ¡Mantén vivo el Sur!", "On a perdu le relais Nord ! Garde le Sud en vie !", "उत्तरी रिले हाथ से गया! दक्षिणी को बचाए रखो!",
             "Abbiamo perso il relè Nord! Tieni in vita il Sud!", "北中継を失った！南は死守しろ！", "북쪽 중계기를 잃었다! 남쪽은 꼭 지켜라!",
             "Het noordrelais is verloren! Houd het zuidrelais in leven!", "Straciliśmy Północny! Utrzymaj Południowy!", "Perdemos o repetidor Norte! Mantenha o Sul vivo!",
             "Северный потерян! Держи Южный!", "北中继没了！保住南中继！")
r_lost_s = L("We lost the South relay! Keep the North one alive!", "خسرنا منصة الجنوب! أبقِ الشمالية حيّة!", "Das Südrelais ist weg! Halt das Nordrelais am Leben!",
             "¡Perdimos el repetidor Sur! ¡Mantén vivo el Norte!", "On a perdu le relais Sud ! Garde le Nord en vie !", "दक्षिणी रिले हाथ से गया! उत्तरी को बचाए रखो!",
             "Abbiamo perso il relè Sud! Tieni in vita il Nord!", "南中継を失った！北は死守しろ！", "남쪽 중계기를 잃었다! 북쪽은 꼭 지켜라!",
             "Het zuidrelais is verloren! Houd het noordrelais in leven!", "Straciliśmy Południowy! Utrzymaj Północny!", "Perdemos o repetidor Sul! Mantenha o Norte vivo!",
             "Южный потерян! Держи Северный!", "南中继没了！保住北中继！")
f_both = L("Both relays went dark.", "انطفأت المنصتان كلتاهما.", "Beide Relais sind ausgefallen.", "Ambos repetidores se apagaron.", "Les deux relais se sont éteints.",
           "दोनों रिले बुझ गए।", "Entrambi i relè si sono spenti.", "両方の中継が沈黙した。", "두 중계기 모두 꺼졌다.", "Beide relais zijn uitgevallen.",
           "Oba przekaźniki zgasły.", "Os dois repetidores apagaram.", "Оба ретранслятора погасли.", "两座中继都哑了。")
r_done = L("Upgrade complete! The network is live. Let them try their raid now.", "اكتملت الترقية! الشبكة تعمل. فليجربوا غارتهم الآن.",
           "Upgrade fertig! Das Netz läuft. Sollen sie ihren Überfall jetzt versuchen.", "¡Mejora completa! La red está activa. Que intenten su asalto ahora.",
           "Mise à niveau terminée ! Le réseau est en ligne. Qu'ils tentent leur raid maintenant.", "अपग्रेड पूरा! नेटवर्क चालू है। अब करके दिखाएँ अपना हमला।",
           "Aggiornamento completato! La rete è attiva. Che ci provino ora, con la loro incursione.", "改修完了！網は生きている。襲撃でも何でもやってみろってんだ。",
           "개량 완료! 통신망이 살아났다. 이제 습격해 보라지.", "Upgrade klaar! Het netwerk draait. Laat ze hun overval nu maar proberen.",
           "Modernizacja zakończona! Sieć działa. Niech teraz spróbują swojego nalotu.", "Melhoria concluída! A rede está no ar. Que tentem o ataque agora.",
           "Модернизация завершена! Сеть работает. Пусть теперь попробуют свой налёт.", "升级完成！网络上线了。让他们现在来劫掠试试。")
t_relay = L("A bonus for every relay still standing", "مكافأة عن كل منصة ما زالت قائمة", "Ein Bonus für jedes Relais, das noch steht", "Una prima por cada repetidor en pie",
            "Une prime pour chaque relais encore debout", "हर बचे हुए रिले का बोनस", "Un premio per ogni relè ancora in piedi", "残った中継ごとのボーナス",
            "남아 있는 중계기마다 보너스", "Een bonus voor elk relais dat nog staat", "Premia za każdy ocalały przekaźnik", "Um bônus por cada repetidor ainda de pé",
            "Премия за каждый уцелевший ретранслятор", "每座幸存的中继都有奖金")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")
d_end = L("When the next distress call goes out from this orbit, somebody will hear it. That's your doing.", "حين تنطلق استغاثة من هذا المدار سيسمعها أحد. وهذا بفضلك.",
          "Wenn der nächste Notruf aus diesem Orbit rausgeht, wird ihn jemand hören. Das ist dein Verdienst.", "Cuando salga la próxima llamada de socorro de esta órbita, alguien la oirá. Gracias a ti.",
          "Quand le prochain appel de détresse partira de cette orbite, quelqu'un l'entendra. C'est grâce à toi.", "जब इस कक्षा से अगली संकट-पुकार जाएगी, कोई उसे सुनेगा। यह तुम्हारी बदौलत है।",
          "Quando partirà la prossima chiamata di soccorso da quest'orbita, qualcuno la sentirà. È merito tuo.", "次にこの軌道から救難信号が出たら、誰かに届く。お前のおかげだ。",
          "다음에 이 궤도에서 구조 요청이 나가면 누군가 들을 거다. 네 덕분이다.", "Als er een volgende noodoproep uit deze baan komt, hoort iemand hem. Dat is jouw werk.",
          "Gdy z tej orbity pójdzie następne wezwanie pomocy, ktoś je usłyszy. To twoja zasługa.", "Quando o próximo pedido de socorro sair desta órbita, alguém vai ouvir. Graças a você.",
          "Когда с этой орбиты уйдёт следующий сигнал бедствия, его услышат. Это твоя заслуга.", "下次这条轨道发出求救，会有人听见。这是你的功劳。")

ST = "{st}"
N, S = (-40000, 60000, 140000), (50000, -55000, 210000)
xyz = lambda p, dx=0, dy=0, dz=0: f"{p[0] + dx} {p[1] + dy} {p[2] + dz}"


def wave(target, text, at):
    return [radio(OKA, text),
            {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 2, "count": "1 + floor(raid / 2)", "race": "pirate", "behaviour": "enemy", "name": "Jammer", "at": at},
            {"type": "spawn", "who": "@r[orbit={st}]", "ship": 32, "count": 1, "race": "pirate", "behaviour": "enemy", "name": "Jammer", "at": at},
            {"type": "wait", "seconds": 2},
            {"type": "shipattack", "ship": "Jammer", "target": "ship " + target}]


loss_checks = [
    iff("guard == 1 and lostn == 0 and alive(North Relay) == 0", [setv("lostn", 1), radio(OKA, r_lost_n)]),
    iff("guard == 1 and losts == 0 and alive(South Relay) == 0", [setv("losts", 1), radio(OKA, r_lost_s)]),
    iff("guard == 1 and lostn == 1 and losts == 1", [setv("guard", 0), {"type": "fail", "title": f_both}]),
]

mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": OKA, "offer": offer,
    "stations": [55, 56, 57, 40, 41, 42, 43, 44, 65, 67, 69, 80, 82, 84],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 50000, "startsWhen": "rank >= 3",
    "variables": [{"name": n, "value": 0} for n in ["st", "guard", "raid", "lostn", "losts", "relays"]],
    "steps": [
        setv("st", "missionstation"),
        dialog((OKA, d1)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Two relays (freighter hulls holding still), far apart; each minute a raid on one of them in turn. Lost when both are gone; paid per relay left."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 1, "race": "midorian", "behaviour": "friendly", "name": "North Relay", "at": xyz(N), "hull": "3 + 0.75 * (players - 1)"},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 1, "race": "midorian", "behaviour": "friendly", "name": "South Relay", "at": xyz(S), "hull": "3 + 0.75 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        {"type": "shipaction", "ship": "North Relay", "action": "hold"},
        {"type": "shipaction", "ship": "South Relay", "action": "hold"},
        setv("guard", 1),
        {"type": "every", "seconds": 2, "steps": [
            *loss_checks,
        ]},
        iff("players >= 2", [radio(OKA, r_north, "@a[role=1]"), radio(OKA, r_south, "@a[role=2]")]),
        {"type": "waypoint", "station": ST, "at": xyz(N)},
        {"type": "objective", "text": o_hold, "station": ST},
        {"type": "music", "track": "battle"},
        {"type": "timer", "seconds": 240, "label": t_upgrade},
        {"type": "checkpoint", "name": "holding"},
        {"type": "repeat", "count": 4, "as": "raid", "steps": [
            iff("raid == 1 or raid == 3",
                [{"type": "waypoint", "station": ST, "at": xyz(N)}] + wave("North Relay", r_at_n, xyz(N, 60000, 20000, 60000)),
                [{"type": "waypoint", "station": ST, "at": xyz(S)}] + wave("South Relay", r_at_s, xyz(S, -60000, -20000, 70000))),
            {"type": "wait", "seconds": 58},
            iff("guard == 1", [{"type": "points", "who": "@alive[orbit={st}]", "amount": 1}]),
        ]},
        {"type": "timer", "stop": True},
        *loss_checks,
        setv("guard", 0),
        setv("relays", "2 - lostn - losts"),
        radio(OKA, r_done),
        {"type": "reward", "credits": "relays * 15000", "title": t_relay},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        dialog((OKA, d_end)),
        {"type": "standing", "race": "midorian", "amount": 5},
        {"type": "complete"},
    ],
}
write("signal_fire", mission, sys.argv[1])
