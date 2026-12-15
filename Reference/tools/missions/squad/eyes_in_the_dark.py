# Writes Resources/GoF2Base/events/eyes_in_the_dark.gof2mission.bytes: python -I eyes_in_the_dark.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

AMA = "nivelian female Surveyor Ama-Teru"

title = L("Eyes in the Dark", "عيون في الظلام", "Augen im Dunkeln", "Ojos en la oscuridad", "Des yeux dans le noir", "अँधेरे में आँखें", "Occhi nel buio",
          "闇の中の目", "어둠 속의 눈", "Ogen in het donker", "Oczy w ciemności", "Olhos no escuro", "Глаза во тьме", "黑暗中的眼睛")
offer = L(
    "My survey probes in this orbit went silent one after another. I need three sensor readings from where they vanished, taken up close and held steady. Something is out there. A squad can split the three points between them.",
    "صمتت مسابير المسح خاصتي في هذا المدار واحدًا تلو الآخر. أحتاج ثلاث قراءات استشعار من حيث اختفت، تُؤخذ عن قرب وبثبات. ثمة شيء هناك. يمكن للسرب أن يتقاسم النقاط الثلاث.",
    "Meine Vermessungssonden in diesem Orbit sind eine nach der anderen verstummt. Ich brauche drei Sensormessungen von dort, wo sie verschwunden sind, aus der Nähe und ruhig gehalten. Da draußen ist etwas. Eine Staffel kann die drei Punkte unter sich aufteilen.",
    "Mis sondas de reconocimiento en esta órbita se silenciaron una tras otra. Necesito tres lecturas de sensores desde donde desaparecieron, tomadas de cerca y mantenidas estables. Hay algo ahí fuera. Un escuadrón puede repartirse los tres puntos.",
    "Mes sondes de relevé sur cette orbite se sont tues l'une après l'autre. Il me faut trois lectures de capteurs là où elles ont disparu, prises de près et tenues stables. Il y a quelque chose là-dehors. Un escadron peut se partager les trois points.",
    "इस कक्षा में मेरे सर्वेक्षण प्रोब एक के बाद एक ख़ामोश हो गए। मुझे वहाँ से तीन सेंसर रीडिंग चाहिए जहाँ वे ग़ायब हुए, पास जाकर और स्थिर रहकर ली गई। वहाँ कुछ है। स्क्वॉड तीनों बिंदु आपस में बाँट सकता है।",
    "Le mie sonde di rilevamento in quest'orbita si sono zittite una dopo l'altra. Mi servono tre letture dei sensori da dove sono sparite, prese da vicino e tenute ferme. Là fuori c'è qualcosa. Una squadriglia può dividersi i tre punti.",
    "この軌道の観測プローブが次々と沈黙した。消えた場所で、近くからじっと保持したセンサー測定が三つ必要だ。何かがいる。部隊なら三地点を分担できる。",
    "이 궤도의 탐사 탐침들이 하나씩 침묵했다. 사라진 곳에서 가까이 붙어 안정적으로 유지한 센서 측정 세 개가 필요하다. 저기 뭔가 있다. 편대라면 세 지점을 나눠 맡을 수 있다.",
    "Mijn meetsondes in deze baan vielen een voor een stil. Ik heb drie sensormetingen nodig van waar ze verdwenen, van dichtbij en stil gehouden. Er is daar iets. Een eskader kan de drie punten verdelen.",
    "Moje sondy pomiarowe na tej orbicie milkły jedna po drugiej. Potrzebuję trzech odczytów czujników z miejsc, gdzie zniknęły, zrobionych z bliska i stabilnie. Coś tam jest. Eskadra może podzielić się trzema punktami.",
    "Minhas sondas de levantamento nesta órbita silenciaram uma após a outra. Preciso de três leituras de sensores de onde elas sumiram, feitas de perto e mantidas estáveis. Há algo lá fora. Um esquadrão pode dividir os três pontos.",
    "Мои зонды на этой орбите замолкали один за другим. Мне нужны три показания датчиков оттуда, где они пропали, снятые вблизи и без рывков. Там что-то есть. Звено может поделить три точки.",
    "我在这条轨道上的勘测探针一个接一个失联了。我需要在它们消失的地方贴近、稳定地取三份传感器读数。外面有东西。小队可以分头负责三个点。")
d1 = L("Three points. Fly to each and hold within six kilometres until the reading completes. Fly off and it pauses.",
       "ثلاث نقاط. طِر إلى كل منها وابقَ ضمن ستة كيلومترات حتى تكتمل القراءة. إن ابتعدت تتوقف.",
       "Drei Punkte. Flieg zu jedem und bleib innerhalb von sechs Kilometern, bis die Messung fertig ist. Fliegst du weg, pausiert sie.",
       "Tres puntos. Vuela a cada uno y mantente a menos de seis kilómetros hasta que termine la lectura. Si te alejas, se detiene.",
       "Trois points. Va à chacun et reste à moins de six kilomètres jusqu'à la fin de la lecture. Éloigne-toi et elle s'interrompt.",
       "तीन बिंदु। हर एक तक उड़ो और रीडिंग पूरी होने तक छह किलोमीटर के भीतर रहो। दूर गए तो रुक जाएगी।",
       "Tre punti. Vola a ciascuno e resta entro sei chilometri finché la lettura non è completa. Se ti allontani, si ferma.",
       "三地点だ。それぞれに飛んで、測定が終わるまで六キロ以内にとどまれ。離れると中断する。",
       "세 지점이다. 각 지점으로 날아가 측정이 끝날 때까지 6킬로미터 안에 머물러라. 벗어나면 멈춘다.",
       "Drie punten. Vlieg naar elk punt en blijf binnen zes kilometer tot de meting klaar is. Vlieg je weg, dan pauzeert ze.",
       "Trzy punkty. Leć do każdego i trzymaj się w promieniu sześciu kilometrów, aż odczyt się skończy. Odlecisz, to się wstrzyma.",
       "Três pontos. Voe até cada um e fique a menos de seis quilômetros até a leitura terminar. Se se afastar, ela pausa.",
       "Три точки. Лети к каждой и держись в шести километрах, пока не закончится замер. Отлетишь — он встанет.",
       "三个点。飞到每个点，保持在六公里内直到读数完成。飞远了就会暂停。")
d2 = L("Whatever ate my probes may still be watching. Be careful.", "ما التهم مسابيري ربما ما زال يراقب. كن حذرًا.",
       "Was auch immer meine Sonden gefressen hat, sieht vielleicht noch zu. Sei vorsichtig.", "Lo que se comió mis sondas puede que aún esté mirando. Ten cuidado.",
       "Ce qui a dévoré mes sondes regarde peut-être encore. Sois prudent.", "जिसने मेरे प्रोब निगले, वह शायद अब भी देख रहा हो। सावधान रहना।",
       "Qualunque cosa abbia divorato le mie sonde potrebbe stare ancora guardando. Stai attento.", "プローブを食ったものが、まだ見ているかもしれない。気をつけて。",
       "내 탐침을 삼킨 게 뭐든 아직 지켜보고 있을지 모른다. 조심해.", "Wat mijn sondes ook heeft opgegeten, kijkt misschien nog mee. Wees voorzichtig.",
       "Cokolwiek pożarło moje sondy, może wciąż patrzeć. Uważaj.", "O que quer que tenha devorado minhas sondas pode ainda estar observando. Cuidado.",
       "То, что съело мои зонды, может до сих пор наблюдать. Осторожнее.", "吞掉我探针的东西可能还在看着。小心。")
o_launch = L("Launch for the survey", "انطلق للمسح", "Starte zur Vermessung", "Despega para el reconocimiento", "Décolle pour le relevé", "सर्वेक्षण के लिए उड़ान भरो",
             "Decolla per il rilevamento", "観測のため発進せよ", "탐사를 위해 출격하라", "Vertrek voor de meting", "Wystartuj na pomiary", "Decole para o levantamento",
             "Вылетай на съёмку", "起飞执行勘测")
o_read = L("Take sensor readings at the three survey points", "خذ قراءات الاستشعار عند نقاط المسح الثلاث", "Nimm Sensormessungen an den drei Vermessungspunkten",
           "Toma lecturas de sensores en los tres puntos", "Prends des lectures aux trois points de relevé", "तीनों सर्वेक्षण बिंदुओं पर सेंसर रीडिंग लो",
           "Prendi le letture dei sensori nei tre punti", "三つの観測地点でセンサー測定を行え", "세 탐사 지점에서 센서 측정을 하라",
           "Neem sensormetingen op de drie meetpunten", "Zrób odczyty czujników w trzech punktach", "Faça leituras de sensores nos três pontos",
           "Сними показания датчиков в трёх точках", "在三个勘测点读取传感器数据")
r_a = L("Point Alpha is yours.", "النقطة ألفا لك.", "Punkt Alpha gehört dir.", "El punto Alfa es tuyo.", "Le point Alpha est pour toi.", "बिंदु अल्फ़ा तुम्हारा है।",
        "Il punto Alfa è tuo.", "アルファ地点はお前の担当だ。", "알파 지점은 네 담당이다.", "Punt Alfa is van jou.", "Punkt Alfa jest twój.", "O ponto Alfa é seu.",
        "Точка Альфа — твоя.", "阿尔法点归你。")
r_b = L("Point Beta is yours.", "النقطة بيتا لك.", "Punkt Beta gehört dir.", "El punto Beta es tuyo.", "Le point Bêta est pour toi.", "बिंदु बीटा तुम्हारा है।",
        "Il punto Beta è tuo.", "ベータ地点はお前の担当だ。", "베타 지점은 네 담당이다.", "Punt Bèta is van jou.", "Punkt Beta jest twój.", "O ponto Beta é seu.",
        "Точка Бета — твоя.", "贝塔点归你。")
r_c = L("Point Gamma is yours.", "النقطة غاما لك.", "Punkt Gamma gehört dir.", "El punto Gamma es tuyo.", "Le point Gamma est pour toi.", "बिंदु गामा तुम्हारा है।",
        "Il punto Gamma è tuo.", "ガンマ地点はお前の担当だ。", "감마 지점은 네 담당이다.", "Punt Gamma is van jou.", "Punkt Gamma jest twój.", "O ponto Gama é seu.",
        "Точка Гамма — твоя.", "伽马点归你。")
r_contact = L("Contact at the survey point! Those aren't probes.", "تواصل عند نقطة المسح! تلك ليست مسابير.", "Kontakt am Vermessungspunkt! Das sind keine Sonden.",
              "¡Contacto en el punto! Eso no son sondas.", "Contact au point de relevé ! Ce ne sont pas des sondes.", "सर्वेक्षण बिंदु पर संपर्क! वे प्रोब नहीं हैं।",
              "Contatto al punto di rilevamento! Quelle non sono sonde.", "観測地点に反応！プローブじゃない。", "탐사 지점에 접촉! 저건 탐침이 아니다.",
              "Contact bij het meetpunt! Dat zijn geen sondes.", "Kontakt w punkcie pomiarowym! To nie są sondy.", "Contato no ponto! Aquilo não são sondas.",
              "Контакт в точке съёмки! Это не зонды.", "勘测点有接触！那些不是探针。")
r_da = L("Alpha reading complete.", "اكتملت قراءة ألفا.", "Messung Alpha abgeschlossen.", "Lectura Alfa completa.", "Lecture Alpha terminée.", "अल्फ़ा रीडिंग पूरी।",
         "Lettura Alfa completata.", "アルファの測定完了。", "알파 측정 완료.", "Meting Alfa voltooid.", "Odczyt Alfa ukończony.", "Leitura Alfa concluída.",
         "Замер Альфа готов.", "阿尔法读数完成。")
r_db = L("Beta reading complete.", "اكتملت قراءة بيتا.", "Messung Beta abgeschlossen.", "Lectura Beta completa.", "Lecture Bêta terminée.", "बीटा रीडिंग पूरी।",
         "Lettura Beta completata.", "ベータの測定完了。", "베타 측정 완료.", "Meting Bèta voltooid.", "Odczyt Beta ukończony.", "Leitura Beta concluída.",
         "Замер Бета готов.", "贝塔读数完成。")
r_dc = L("Gamma reading complete.", "اكتملت قراءة غاما.", "Messung Gamma abgeschlossen.", "Lectura Gamma completa.", "Lecture Gamma terminée.", "गामा रीडिंग पूरी।",
         "Lettura Gamma completata.", "ガンマの測定完了。", "감마 측정 완료.", "Meting Gamma voltooid.", "Odczyt Gamma ukończony.", "Leitura Gama concluída.",
         "Замер Гамма готов.", "伽马读数完成。")
r_watcher = L("All three readings. Oh no. Those aren't echoes, they're engines. Something big is right on top of you!",
              "القراءات الثلاث كلها. يا إلهي. هذه ليست أصداء بل محركات. شيء ضخم فوقك تمامًا!",
              "Alle drei Messungen. Oh nein. Das sind keine Echos, das sind Triebwerke. Etwas Großes ist direkt über dir!",
              "Las tres lecturas. Oh, no. Eso no son ecos, son motores. ¡Hay algo enorme justo encima de ti!",
              "Les trois lectures. Oh non. Ce ne sont pas des échos, ce sont des moteurs. Quelque chose d'énorme est juste sur toi !",
              "तीनों रीडिंग। अरे नहीं। ये प्रतिध्वनियाँ नहीं, इंजन हैं। कोई बड़ी चीज़ ठीक तुम्हारे ऊपर है!",
              "Tutte e tre le letture. Oh, no. Quelli non sono echi, sono motori. Qualcosa di enorme ti è proprio addosso!",
              "三つとも測定完了。待って。これは反響じゃない、エンジンだ。何か巨大なものが真上にいる！",
              "세 측정 모두 완료. 안 돼. 저건 메아리가 아니라 엔진이야. 뭔가 거대한 게 바로 위에 있어!",
              "Alle drie de metingen. O nee. Dat zijn geen echo's, dat zijn motoren. Er zit iets groots recht boven je!",
              "Wszystkie trzy odczyty. O nie. To nie echa, to silniki. Coś wielkiego jest tuż nad tobą!",
              "As três leituras. Ah, não. Aquilo não são ecos, são motores. Tem algo enorme bem em cima de você!",
              "Все три замера. О нет. Это не эхо, это двигатели. Что-то огромное прямо над тобой!",
              "三份读数都有了。糟了。那不是回波，是引擎。有个大家伙就在你头顶！")
o_watcher = L("Destroy the Watcher", "دمّر المراقب", "Zerstöre den Wächter", "Destruye al Vigía", "Détruis le Guetteur", "द्रष्टा को नष्ट करो", "Distruggi il Guardiano",
              "監視者を破壊せよ", "감시자를 파괴하라", "Vernietig de Wachter", "Zniszcz Obserwatora", "Destrua o Vigia", "Уничтожь Наблюдателя", "摧毁守望者")
r_done = L("It's gone. And my probes' last data came through with it. Come back, pilot.", "لقد انتهى. وآخر بيانات مسابيري وصلت معه. عد أيها الطيار.",
           "Es ist weg. Und die letzten Daten meiner Sonden sind mit durchgekommen. Komm zurück, Pilot.", "Se ha ido. Y los últimos datos de mis sondas llegaron con él. Vuelve, piloto.",
           "Il a disparu. Et les dernières données de mes sondes sont arrivées avec. Reviens, pilote.", "वह ख़त्म हुआ। और मेरे प्रोब का आख़िरी डेटा भी आ गया। लौट आओ, पायलट।",
           "È sparito. E gli ultimi dati delle mie sonde sono arrivati con lui. Torna, pilota.", "消えた。プローブの最後のデータも一緒に届いた。戻ってきて、パイロット。",
           "사라졌어. 내 탐침의 마지막 데이터도 같이 들어왔어. 돌아와, 파일럿.", "Het is weg. En de laatste gegevens van mijn sondes kwamen mee. Kom terug, piloot.",
           "Zniknął. I ostatnie dane moich sond dotarły razem z nim. Wracaj, pilocie.", "Sumiu. E os últimos dados das minhas sondas vieram junto. Volte, piloto.",
           "Его нет. И последние данные моих зондов пришли вместе с ним. Возвращайся, пилот.", "它没了。我探针最后的数据也一起传回来了。回来吧，飞行员。")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")
d_end = L("Whatever that was, it was guarding something. When I find out what, I'll need you again.", "مهما كان ذلك، كان يحرس شيئًا. حين أعرف ما هو سأحتاجك مجددًا.",
          "Was auch immer das war, es hat etwas bewacht. Wenn ich herausfinde, was, brauche ich dich wieder.", "Fuera lo que fuera, custodiaba algo. Cuando sepa qué, te volveré a necesitar.",
          "Quoi que ce fût, ça gardait quelque chose. Quand je saurai quoi, j'aurai encore besoin de toi.", "वह जो भी था, किसी चीज़ की रखवाली कर रहा था। जब पता चलेगा क्या, मुझे फिर तुम्हारी ज़रूरत होगी।",
          "Qualunque cosa fosse, stava custodendo qualcosa. Quando scoprirò cosa, avrò di nuovo bisogno di te.", "あれが何であれ、何かを守っていた。それが何か分かったら、またあなたが必要になる。",
          "그게 뭐였든 무언가를 지키고 있었어. 그게 뭔지 알아내면 다시 네가 필요할 거야.", "Wat het ook was, het bewaakte iets. Als ik weet wat, heb ik je weer nodig.",
          "Czymkolwiek to było, czegoś strzegło. Kiedy się dowiem czego, znów będę cię potrzebować.", "Seja lá o que for, estava guardando algo. Quando eu descobrir o quê, vou precisar de você de novo.",
          "Что бы это ни было, оно что-то охраняло. Когда выясню что, ты мне снова понадобишься.", "不管那是什么，它在守护某样东西。等我查清是什么，还会再找你。")

ST = "{st}"
P = {"a": (-90000, 12000, 150000), "b": (70000, -8000, 210000), "c": (-20000, 25000, 330000)}
RANGE, NEED = 96000, 40   # 6 km on the HUD (16 units/m), seconds of holding


def spot(k):
    return " ".join(map(str, P[k]))


def point_steps(k, done_text):
    x, y, z = P[k]
    return [
        iff(f"d{k} == 0 and {near('@alive[orbit={st}]', x, y, z, RANGE)}", [
            setv(k, f"{k} + 2"),
            iff(f"seen{k} == 0", [
                setv(f"seen{k}", 1),
                radio(AMA, r_contact),
                {"type": "spawn", "who": "@r[orbit={st}]", "ship": 8, "count": "1 + floor(players / 2)", "race": "void", "behaviour": "enemy",
                 "name": "Void Hunter", "at": f"{x + 20000} {y + 5000} {z + 20000}"},
            ]),
        ]),
        iff(f"d{k} == 0 and {k} >= {NEED}", [
            setv(f"d{k}", 1), radio(AMA, done_text), {"type": "sound", "sound": "success"},
            {"type": "points", "who": "@alive[orbit={st}]", "amount": 1},
        ]),
    ]


mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": AMA, "offer": offer,
    "stations": [20, 21, 23, 24, 55, 56, 57, 40, 41, 42, 43, 44, 75, 76, 77, 79],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 65000, "startsWhen": "rank >= 4",
    "variables": [{"name": n, "value": 0} for n in ["st", "a", "b", "c", "da", "db", "dc", "seena", "seenb", "seenc"]],
    "steps": [
        setv("st", "missionstation"),
        dialog((AMA, d1), (AMA, d2)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Three points in the mission's orbit, any order: someone alive there within 6 km fills it 2 a tick (40 = done); the first visit to each brings Void hunters. Then the Watcher."},
        {"type": "waypoint", "station": ST, "at": spot("a")},
        {"type": "objective", "text": o_read, "station": ST},
        iff("players >= 2", [radio(AMA, r_a, "@a[role=1]"), radio(AMA, r_b, "@a[role=2]"), radio(AMA, r_c, "@a[role=3]")]),
        {"type": "every", "seconds": 2, "steps": point_steps("a", r_da) + point_steps("b", r_db) + point_steps("c", r_dc) + [
            # the marker moves on to the next point not yet read
            iff("da == 1 and db == 0", [{"type": "waypoint", "station": ST, "at": spot("b")}]),
            iff("da == 1 and db == 1 and dc == 0", [{"type": "waypoint", "station": ST, "at": spot("c")}]),
            iff("da == 0 and db == 1", [{"type": "waypoint", "station": ST, "at": spot("a")}]),
        ]},
        {"type": "waituntil", "condition": "da + db + dc >= 3"},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "checkpoint", "name": "readings"},
        {"type": "music", "track": "battle"},
        radio(AMA, r_watcher),
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 8, "count": 1, "race": "void", "behaviour": "enemy", "name": "Watcher",
         "at": "-30000 40000 240000", "hull": "5 + 1.5 * (players - 1)", "guns": 1.4},
        {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 8, "count": "1 + floor(players / 2)", "race": "void", "behaviour": "enemy",
         "name": "Void Hunter", "at": "-10000 35000 260000"},
        {"type": "objective", "text": o_watcher, "station": ST},
        {"type": "wait", "seconds": 4},
        {"type": "waituntil", "condition": "alive(Watcher) == 0"},
        radio(AMA, r_done),
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        dialog((AMA, d_end)),
        {"type": "standing", "race": "nivelian", "amount": 5},
        {"type": "complete"},
    ],
}
write("eyes_in_the_dark", mission, sys.argv[1])
