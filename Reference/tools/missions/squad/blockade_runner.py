# Writes Resources/GoF2Base/events/blockade_runner.gof2mission.bytes: python -I blockade_runner.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

CAP = "terran male Captain Rourke"
GHRASS = "vossk male Commander Ghrass"

title = L("Blockade Runner", "كاسر الحصار", "Blockadebrecher", "Rompebloqueos", "Briseur de blocus", "नाकाबंदी तोड़ने वाला",
          "Forzatore di blocchi", "封鎖突破", "봉쇄 돌파", "Blokkadebreker", "Łamacz blokady", "Furador de bloqueio",
          "Прорыв блокады", "封锁突破者")
offer = L(
    "Three freighters of medicine for the colony at Dekato, and a Vossk picket line right across the lane. They shoot anything that runs. Fly escort, punch through, and every freighter that makes it pays a bonus. Bring a squad: the Vossk will.",
    "ثلاث سفن شحن محمّلة بالدواء لمستعمرة ديكاتو، وخط حراسة فوسك يقطع الممر. يطلقون النار على كل من يحاول العبور. رافقها، اخترق الخط، وكل سفينة تصل تجلب مكافأة. أحضر سربًا: فالفوسك سيحضرون سربهم.",
    "Drei Frachter voller Medizin für die Kolonie auf Dekato, und eine Vossk-Postenkette quer über der Route. Die schießen auf alles, was durchbrechen will. Flieg Geleitschutz, brich durch, und jeder Frachter, der ankommt, bringt einen Bonus. Bring eine Staffel mit: Die Vossk tun es auch.",
    "Tres cargueros con medicinas para la colonia de Dekato y una línea de piquetes vossk cruzada en la ruta. Disparan a todo lo que intente pasar. Escóltalos, abre brecha, y cada carguero que llegue paga una prima. Trae un escuadrón: los vossk traerán el suyo.",
    "Trois cargos de médicaments pour la colonie de Dekato, et une ligne de piquets vossk en travers de la route. Ils tirent sur tout ce qui tente de passer. Escorte-les, perce la ligne, et chaque cargo qui arrive rapporte une prime. Amène un escadron : les Vossk en auront un.",
    "डेकाटो की बस्ती के लिए दवाइयों से भरे तीन मालवाहक, और रास्ते के ठीक आर-पार वॉस्क की पहरा-पंक्ति। जो भी भागने की कोशिश करे, वे उस पर गोली चलाते हैं। साथ उड़ो, पंक्ति तोड़ो, और पहुँचने वाले हर मालवाहक पर बोनस मिलेगा। स्क्वॉड लाओ: वॉस्क भी लाएँगे।",
    "Tre cargo carichi di medicinali per la colonia di Dekato, e una linea di picchetti vossk di traverso sulla rotta. Sparano a tutto ciò che prova a passare. Scortali, sfonda, e ogni cargo che arriva vale un premio. Porta una squadriglia: i Vossk ne avranno una.",
    "デカトの入植地へ医薬品を運ぶ貨物船が三隻。そして航路を横切るヴォスクの哨戒線。突破しようとするものは何でも撃ってくる。護衛して突き抜けろ。たどり着いた貨物船一隻ごとにボーナスを払う。部隊を連れてこい。ヴォスクもそうする。",
    "데카토 정착지로 가는 의약품 화물선 세 척, 그리고 항로를 가로막은 보스크 초계선. 빠져나가려는 건 뭐든 쏜다. 호위해서 돌파해라. 도착하는 화물선마다 보너스를 주겠다. 편대를 데려와라. 보스크도 그럴 테니까.",
    "Drie vrachtschepen vol medicijnen voor de kolonie op Dekato, en een Vossk-postenlinie dwars over de route. Ze schieten op alles wat probeert door te breken. Escorteer ze, breek door, en elk vrachtschip dat aankomt levert een bonus op. Neem een eskader mee: de Vossk doen dat ook.",
    "Trzy frachtowce z lekami dla kolonii na Dekato i linia posterunków Vossków w poprzek szlaku. Strzelają do wszystkiego, co próbuje się przebić. Eskortuj je, przebij się, a każdy frachtowiec, który dotrze, to premia. Weź eskadrę: Vossk też będą mieli swoją.",
    "Três cargueiros de remédios para a colônia de Dekato, e uma linha de piquetes vossk atravessada na rota. Eles atiram em tudo que tenta passar. Escolte, rompa a linha, e cada cargueiro que chegar vale um bônus. Traga um esquadrão: os vossk vão trazer o deles.",
    "Три грузовика с лекарствами для колонии на Декато и цепь восских пикетов поперёк трассы. Они стреляют во всё, что пытается прорваться. Сопроводи их, пробей строй, и за каждый дошедший грузовик будет премия. Бери звено: восски своё приведут.",
    "三艘满载药品的货船要送往德卡托的殖民地，而沃斯克的哨戒线正横在航道上。他们会向任何试图突围的船开火。护航、突破，每艘抵达的货船都有奖金。带上小队吧：沃斯克也会。")

d1 = L("The freighters launch from here and run for the jump point at the edge of the orbit. The Vossk picket sits right across it.",
       "تنطلق سفن الشحن من هنا وتندفع نحو نقطة القفز عند حافة المدار. وخط حراسة الفوسك يقف في طريقها تمامًا.",
       "Die Frachter starten hier und laufen auf den Sprungpunkt am Rand des Orbits zu. Die Vossk-Posten stehen genau davor.",
       "Los cargueros despegan de aquí y corren hacia el punto de salto en el borde de la órbita. Los piquetes vossk están justo delante.",
       "Les cargos décollent d'ici et filent vers le point de saut au bord de l'orbite. Les piquets vossk sont juste en travers.",
       "मालवाहक यहीं से उड़ान भरते हैं और कक्षा के किनारे वाले जंप पॉइंट की ओर भागते हैं। वॉस्क की पहरा-पंक्ति ठीक उसी के सामने है।",
       "I cargo partono da qui e corrono verso il punto di salto ai margini dell'orbita. I picchetti vossk sono proprio lì davanti.",
       "貨物船はここから発進し、軌道の端のジャンプポイントへ向かう。ヴォスクの哨戒線はまさにその正面だ。",
       "화물선은 여기서 출발해 궤도 끝의 점프 지점으로 달린다. 보스크 초계선이 바로 그 앞을 막고 있다.",
       "De vrachtschepen vertrekken hier en rennen naar het sprongpunt aan de rand van de baan. De Vossk-posten liggen er recht voor.",
       "Frachtowce startują stąd i pędzą do punktu skoku na skraju orbity. Posterunki Vossków stoją dokładnie na ich drodze.",
       "Os cargueiros decolam daqui e correm para o ponto de salto na borda da órbita. Os piquetes vossk estão bem no caminho.",
       "Грузовики стартуют отсюда и идут к точке прыжка на краю орбиты. Восские пикеты стоят прямо поперёк.",
       "货船从这里起飞，冲向轨道边缘的跃迁点。沃斯克的哨戒线正好横在前面。")
d2 = L("Don't chase their fighters too far. If the freighters die, nothing else matters.",
       "لا تطارد مقاتلاتهم بعيدًا. إن هلكت سفن الشحن فلا شيء آخر يهم.",
       "Jag ihre Jäger nicht zu weit. Wenn die Frachter sterben, zählt nichts anderes.",
       "No persigas a sus cazas demasiado lejos. Si los cargueros caen, nada más importa.",
       "Ne poursuis pas leurs chasseurs trop loin. Si les cargos tombent, rien d'autre ne compte.",
       "उनके लड़ाकू विमानों का बहुत दूर तक पीछा मत करना। अगर मालवाहक मारे गए, तो बाकी किसी चीज़ का कोई मतलब नहीं।",
       "Non inseguire i loro caccia troppo lontano. Se i cargo muoiono, nient'altro conta.",
       "敵の戦闘機を深追いするな。貨物船がやられたら、他のことはどうでもいい。",
       "적 전투기를 너무 멀리 쫓지 마라. 화물선이 죽으면 다른 건 아무 의미 없다.",
       "Jaag hun jagers niet te ver achterna. Als de vrachtschepen sneuvelen, telt niets anders.",
       "Nie ścigaj ich myśliwców za daleko. Jeśli frachtowce zginą, nic innego się nie liczy.",
       "Não persiga os caças deles longe demais. Se os cargueiros morrerem, nada mais importa.",
       "Не гонись за их истребителями слишком далеко. Если погибнут грузовики, остальное неважно.",
       "别把他们的战机追得太远。货船要是没了，其他都无所谓。")
o_launch = L("Launch and meet the freighters", "انطلق والتقِ بسفن الشحن", "Starte und triff die Frachter", "Despega y reúnete con los cargueros",
             "Décolle et rejoins les cargos", "उड़ान भरो और मालवाहकों से मिलो", "Decolla e raggiungi i cargo", "発進して貨物船と合流せよ",
             "출격해서 화물선과 합류하라", "Vertrek en sluit aan bij de vrachtschepen", "Wystartuj i dołącz do frachtowców",
             "Decole e encontre os cargueiros", "Взлетай и встречай грузовики", "起飞并与货船会合")
r_away = L("Runners away. Full burn for the jump point.", "العدّاؤون انطلقوا. بأقصى دفع نحو نقطة القفز.", "Läufer sind unterwegs. Volle Schubkraft zum Sprungpunkt.",
           "Corredores en marcha. A toda potencia hacia el punto de salto.", "Coureurs lancés. Pleine poussée vers le point de saut.",
           "धावक रवाना। जंप पॉइंट की ओर पूरी रफ़्तार।", "Corridori partiti. Spinta massima verso il punto di salto.", "ランナー発進。ジャンプポイントへ全開だ。",
           "러너 출발. 점프 지점까지 최대 추력.", "Lopers vertrokken. Volle kracht naar het sprongpunt.", "Biegacze ruszyli. Pełny ciąg do punktu skoku.",
           "Corredores a caminho. Potência máxima para o ponto de salto.", "Бегуны пошли. Полная тяга к точке прыжка.", "突围船出发。全速冲向跃迁点。")
o_escort = L("Escort the freighters to the jump point", "رافق سفن الشحن إلى نقطة القفز", "Geleite die Frachter zum Sprungpunkt",
             "Escolta a los cargueros hasta el punto de salto", "Escorte les cargos jusqu'au point de saut", "मालवाहकों को जंप पॉइंट तक ले जाओ",
             "Scorta i cargo fino al punto di salto", "貨物船をジャンプポイントまで護衛せよ", "화물선을 점프 지점까지 호위하라",
             "Escorteer de vrachtschepen naar het sprongpunt", "Eskortuj frachtowce do punktu skoku", "Escolte os cargueiros até o ponto de salto",
             "Сопроводи грузовики до точки прыжка", "护送货船到跃迁点")
r_role1 = L("You stay on the freighters. Whatever comes at them goes through you.", "أنت تبقى مع سفن الشحن. كل ما يهاجمها يمر عبرك أولًا.",
            "Du bleibst bei den Frachtern. Was auf sie zukommt, muss erst an dir vorbei.", "Tú te quedas con los cargueros. Lo que vaya a por ellos tendrá que pasar por ti.",
            "Toi, tu restes sur les cargos. Tout ce qui les vise devra passer par toi.", "तुम मालवाहकों के साथ रहो। जो भी उन पर आए, पहले तुमसे होकर गुज़रे।",
            "Tu resta sui cargo. Qualunque cosa li attacchi deve passare da te.", "お前は貨物船に張り付け。奴らに向かうものは全部お前を通る。",
            "너는 화물선 곁에 붙어 있어라. 그들에게 오는 건 전부 너를 거쳐야 한다.", "Jij blijft bij de vrachtschepen. Wat op ze afkomt, moet eerst langs jou.",
            "Ty zostajesz przy frachtowcach. Wszystko, co na nie leci, musi przejść przez ciebie.", "Você fica com os cargueiros. O que vier para cima deles passa por você.",
            "Ты держишься у грузовиков. Всё, что к ним летит, проходит через тебя.", "你守在货船旁边。冲它们来的东西都得先过你这关。")
r_role2 = L("The rest of you, fly ahead and break the picket before the freighters reach it.", "أما البقية فطيروا في المقدمة واكسروا خط الحراسة قبل أن تصله سفن الشحن.",
            "Der Rest fliegt voraus und bricht die Postenkette, bevor die Frachter sie erreichen.", "Los demás, adelantaos y romped los piquetes antes de que lleguen los cargueros.",
            "Les autres, passez devant et cassez les piquets avant que les cargos n'y arrivent.", "बाकी सब आगे उड़ो और मालवाहकों के पहुँचने से पहले पहरा-पंक्ति तोड़ दो।",
            "Voi altri, andate avanti e spezzate i picchetti prima che i cargo li raggiungano.", "残りは先行して、貨物船が着く前に哨戒線を崩せ。",
            "나머지는 앞서 날아가서 화물선이 닿기 전에 초계선을 무너뜨려라.", "De rest vliegt vooruit en breekt de postenlinie voordat de vrachtschepen er zijn.",
            "Reszta leci przodem i rozbija posterunki, zanim frachtowce do nich dotrą.", "O resto, vá na frente e quebre os piquetes antes que os cargueiros cheguem.",
            "Остальные — вперёд, разбейте пикеты до того, как подойдут грузовики.", "其余人飞到前面，在货船到达前打穿哨戒线。")
v_1 = L("Freighters running the line. Burn them all.", "سفن شحن تحاول عبور الخط. أحرقوها جميعًا.", "Frachter laufen gegen die Linie. Verbrennt sie alle.",
        "Cargueros intentando cruzar la línea. Quemadlos a todos.", "Des cargos forcent la ligne. Brûlez-les tous.", "मालवाहक पंक्ति पार कर रहे हैं। सबको जला दो।",
        "Cargo che forzano la linea. Bruciateli tutti.", "貨物船が線を突破しようとしている。全部焼き払え。", "화물선이 선을 넘으려 한다. 전부 태워라.",
        "Vrachtschepen breken door de linie. Verbrand ze allemaal.", "Frachtowce próbują przejść linię. Spalić wszystkie.", "Cargueiros furando a linha. Queimem todos.",
        "Грузовики прорываются через строй. Сжечь всех.", "货船在冲线。全部烧掉。")
v_2 = L("Second picket, close the lane!", "خط الحراسة الثاني، أغلقوا الممر!", "Zweite Postenkette, schließt die Route!", "¡Segundo piquete, cerrad la ruta!",
        "Deuxième piquet, fermez la route !", "दूसरी पहरा-पंक्ति, रास्ता बंद करो!", "Secondo picchetto, chiudete la rotta!", "第二哨戒線、航路を塞げ！",
        "제2 초계선, 항로를 막아라!", "Tweede post, sluit de route af!", "Drugi posterunek, zamknąć szlak!", "Segundo piquete, fechem a rota!",
        "Второй пикет, перекрыть трассу!", "第二哨戒线，封锁航道！")
f_lost = L("Every freighter was destroyed.", "دُمّرت كل سفن الشحن.", "Alle Frachter wurden zerstört.", "Todos los cargueros fueron destruidos.",
           "Tous les cargos ont été détruits.", "सभी मालवाहक नष्ट हो गए।", "Tutti i cargo sono stati distrutti.", "貨物船は全滅した。",
           "화물선이 전부 파괴되었다.", "Alle vrachtschepen zijn vernietigd.", "Wszystkie frachtowce zostały zniszczone.", "Todos os cargueiros foram destruídos.",
           "Все грузовики уничтожены.", "所有货船都被摧毁了。")
r_jump = L("At the jump point. Freighters jumping to Dekato in Eanya. Meet them there.", "عند نقطة القفز. سفن الشحن تقفز إلى ديكاتو في إينيا. التقِ بها هناك.",
           "Am Sprungpunkt. Die Frachter springen nach Dekato in Eanya. Triff sie dort.", "En el punto de salto. Los cargueros saltan a Dekato, en Eanya. Reúnete con ellos allí.",
           "Au point de saut. Les cargos sautent vers Dekato, dans Eanya. Rejoins-les là-bas.", "जंप पॉइंट पर। मालवाहक इआन्या के डेकाटो की ओर जंप कर रहे हैं। वहीं मिलो।",
           "Al punto di salto. I cargo saltano verso Dekato, in Eanya. Raggiungili là.", "ジャンプポイント到達。貨物船はイーニャのデカトへ跳ぶ。向こうで合流しろ。",
           "점프 지점 도착. 화물선이 에아냐의 데카토로 점프한다. 거기서 만나라.", "Bij het sprongpunt. De vrachtschepen springen naar Dekato in Eanya. Zie ze daar.",
           "Punkt skoku. Frachtowce skaczą na Dekato w Eanyi. Spotkaj je tam.", "No ponto de salto. Os cargueiros saltam para Dekato, em Eanya. Encontre-os lá.",
           "Точка прыжка. Грузовики прыгают на Декато в Эанье. Встречай их там.", "到达跃迁点。货船跃迁去埃亚尼亚的德卡托。在那边会合。")
t_through = L("Through the picket", "عبرنا خط الحراسة", "Durch die Postenkette", "Piquete superado", "Ligne franchie", "पहरा-पंक्ति पार",
              "Picchetto superato", "哨戒線突破", "초계선 돌파", "Door de postenlinie", "Posterunek przełamany", "Piquete rompido", "Пикет пройден", "突破哨戒线")
t_follow = L("Follow the freighters to Dekato (Eanya)", "اتبع سفن الشحن إلى ديكاتو (إينيا)", "Folge den Frachtern nach Dekato (Eanya)",
             "Sigue a los cargueros hasta Dekato (Eanya)", "Suis les cargos jusqu'à Dekato (Eanya)", "मालवाहकों के पीछे डेकाटो (इआन्या) जाओ",
             "Segui i cargo fino a Dekato (Eanya)", "貨物船を追ってデカト（イーニャ）へ", "화물선을 따라 데카토(에아냐)로", "Volg de vrachtschepen naar Dekato (Eanya)",
             "Leć za frachtowcami na Dekato (Eanya)", "Siga os cargueiros até Dekato (Eanya)", "Следуй за грузовиками на Декато (Эанья)", "跟随货船前往德卡托（埃亚尼亚）")
o_meet = L("Meet the freighters at Dekato (Eanya)", "التقِ بسفن الشحن في ديكاتو (إينيا)", "Triff die Frachter bei Dekato (Eanya)", "Reúnete con los cargueros en Dekato (Eanya)",
           "Rejoins les cargos à Dekato (Eanya)", "डेकाटो (इआन्या) में मालवाहकों से मिलो", "Raggiungi i cargo a Dekato (Eanya)", "デカト（イーニャ）で貨物船と合流せよ",
           "데카토(에아냐)에서 화물선과 합류하라", "Zie de vrachtschepen bij Dekato (Eanya)", "Spotkaj frachtowce przy Dekato (Eanya)", "Encontre os cargueiros em Dekato (Eanya)",
           "Встреть грузовики у Декато (Эанья)", "在德卡托（埃亚尼亚）与货船会合")
r_followed = L("The picket commander followed us through! Keep him off the freighters.", "قائد خط الحراسة لحق بنا! أبعده عن سفن الشحن.",
               "Der Postenkommandant ist uns gefolgt! Halt ihn von den Frachtern fern.", "¡El comandante del piquete nos ha seguido! Mantenlo lejos de los cargueros.",
               "Le commandant du piquet nous a suivis ! Tiens-le loin des cargos.", "पहरा-पंक्ति का कमांडर हमारे पीछे आ गया! उसे मालवाहकों से दूर रखो।",
               "Il comandante del picchetto ci ha seguiti! Tienilo lontano dai cargo.", "哨戒線の指揮官が追ってきた！貨物船に近づけるな。",
               "초계선 지휘관이 따라왔다! 화물선에서 떼어 놔라.", "De postcommandant is ons gevolgd! Houd hem weg bij de vrachtschepen.",
               "Dowódca posterunku poleciał za nami! Trzymaj go z dala od frachtowców.", "O comandante do piquete nos seguiu! Mantenha-o longe dos cargueiros.",
               "Командир пикета прошёл за нами! Не подпускай его к грузовикам.", "哨戒线指挥官追过来了！别让他靠近货船。")
v_ghrass = L("You run well, little ships. Not well enough.", "تجرين جيدًا أيتها السفن الصغيرة. لكن ليس بما يكفي.", "Ihr lauft gut, kleine Schiffe. Nicht gut genug.",
             "Corréis bien, navecitas. No lo bastante.", "Vous courez bien, petits vaisseaux. Pas assez bien.", "तुम अच्छा भागते हो, छोटे जहाज़ो। पर काफ़ी अच्छा नहीं।",
             "Correte bene, navicelle. Non abbastanza.", "よく走るな、小舟ども。だが足りん。", "잘 달리는군, 작은 배들아. 하지만 충분치 않다.",
             "Jullie lopen goed, scheepjes. Niet goed genoeg.", "Dobrze uciekacie, stateczki. Nie dość dobrze.", "Vocês correm bem, naviozinhos. Não o bastante.",
             "Хорошо бежите, кораблики. Недостаточно хорошо.", "跑得不错，小船们。但还不够。")
o_bring = L("Bring the freighters in to Dekato", "أوصل سفن الشحن إلى ديكاتو", "Bring die Frachter nach Dekato", "Lleva los cargueros hasta Dekato",
            "Amène les cargos jusqu'à Dekato", "मालवाहकों को डेकाटो तक पहुँचाओ", "Porta i cargo fino a Dekato", "貨物船をデカトへ送り届けよ",
            "화물선을 데카토까지 데려가라", "Breng de vrachtschepen naar Dekato", "Doprowadź frachtowce do Dekato", "Leve os cargueiros até Dekato",
            "Доведи грузовики до Декато", "把货船送进德卡托")
t_bonus = L("A bonus for every freighter delivered", "مكافأة عن كل سفينة شحن وصلت", "Ein Bonus für jeden gelieferten Frachter", "Una prima por cada carguero entregado",
            "Une prime pour chaque cargo livré", "हर पहुँचाए गए मालवाहक का बोनस", "Un premio per ogni cargo consegnato", "届けた貨物船ごとのボーナス",
            "도착한 화물선마다 보너스", "Een bonus voor elk afgeleverd vrachtschip", "Premia za każdy dostarczony frachtowiec", "Um bônus por cada cargueiro entregue",
            "Премия за каждый доставленный грузовик", "每艘送达的货船都有奖金")
r_dock = L("Freighters docking. Come aboard, pilot.", "سفن الشحن ترسو. تعال على متنها أيها الطيار.", "Die Frachter docken an. Komm an Bord, Pilot.",
           "Los cargueros atracan. Sube a bordo, piloto.", "Les cargos s'amarrent. Monte à bord, pilote.", "मालवाहक डॉक हो रहे हैं। अंदर आओ, पायलट।",
           "I cargo attraccano. Sali a bordo, pilota.", "貨物船、着艦中。乗ってこい、パイロット。", "화물선 도킹 중. 올라와라, 파일럿.",
           "De vrachtschepen leggen aan. Kom aan boord, piloot.", "Frachtowce dokują. Wejdź na pokład, pilocie.", "Cargueiros atracando. Suba a bordo, piloto.",
           "Грузовики стыкуются. Поднимайся на борт, пилот.", "货船正在对接。上来吧，飞行员。")
o_dock = L("Dock at Dekato for your pay", "ارسُ في ديكاتو لتقبض أجرك", "Docke auf Dekato für deine Bezahlung", "Atraca en Dekato para cobrar",
           "Amarre-toi à Dekato pour ta paie", "भुगतान के लिए डेकाटो पर डॉक करो", "Attracca a Dekato per la paga", "報酬を受け取りにデカトへ着艦せよ",
           "보수를 받으러 데카토에 도킹하라", "Leg aan bij Dekato voor je loon", "Zadokuj na Dekato po zapłatę", "Atraque em Dekato para receber",
           "Пристыкуйся к Декато за оплатой", "在德卡托对接领取报酬")
d_end = L("The colony gets its medicine. A trader at the bar offered me three times the price for the cargo, though. Your call: you flew it.",
          "المستعمرة ستحصل على دوائها. لكن تاجرًا في الحانة عرض عليّ ثلاثة أضعاف ثمن الشحنة. القرار لك: أنت من طار بها.",
          "Die Kolonie bekommt ihre Medizin. Ein Händler an der Bar hat mir allerdings das Dreifache für die Ladung geboten. Deine Entscheidung: Du bist sie geflogen.",
          "La colonia recibe sus medicinas. Aunque un comerciante del bar me ofreció el triple por la carga. Tú decides: tú la trajiste.",
          "La colonie aura ses médicaments. Mais un marchand au bar m'a offert le triple pour la cargaison. À toi de voir : c'est toi qui l'as amenée.",
          "बस्ती को उसकी दवाइयाँ मिल जाएँगी। पर बार में एक व्यापारी ने माल का तीन गुना दाम देने की पेशकश की है। फ़ैसला तुम्हारा: उड़ाकर तुम लाए हो।",
          "La colonia avrà le sue medicine. Però un mercante al bar mi ha offerto il triplo per il carico. Decidi tu: l'hai portato tu.",
          "入植地は薬を受け取れる。ただ、酒場の商人が積荷に三倍の値をつけてきた。決めるのはお前だ。運んだのはお前だからな。",
          "정착지는 약을 받게 된다. 그런데 바에서 상인 하나가 화물값의 세 배를 부르더군. 네가 정해라. 날아온 건 너니까.",
          "De kolonie krijgt haar medicijnen. Maar een handelaar in de bar bood me het drievoudige voor de lading. Jij beslist: jij hebt ze gevlogen.",
          "Kolonia dostanie swoje leki. Ale handlarz w barze zaproponował mi trzy razy tyle za ładunek. Twoja decyzja: to ty go przywiozłeś.",
          "A colônia recebe seus remédios. Mas um comerciante no bar me ofereceu o triplo pela carga. A decisão é sua: foi você quem a trouxe.",
          "Колония получит лекарства. Правда, торговец в баре предложил мне за груз втрое больше. Решай сам: вёз-то ты.",
          "殖民地能拿到药了。不过酒吧里有个商人出三倍价钱买这批货。你来决定：是你把它送来的。")
q = L("Deliver the medicine to the colony, or sell it to the trader for 40 000 credits?", "هل تسلّم الدواء للمستعمرة أم تبيعه للتاجر مقابل 40 000 رصيد؟",
      "Die Medizin an die Kolonie liefern oder für 40 000 Credits an den Händler verkaufen?", "¿Entregar las medicinas a la colonia o vendérselas al comerciante por 40 000 créditos?",
      "Livrer les médicaments à la colonie, ou les vendre au marchand pour 40 000 crédits ?", "दवाइयाँ बस्ती को दें, या व्यापारी को 40 000 क्रेडिट में बेच दें?",
      "Consegnare le medicine alla colonia o venderle al mercante per 40 000 crediti?", "薬を入植地に届けるか、商人に40 000クレジットで売るか？",
      "약을 정착지에 전달할까, 아니면 상인에게 40 000 크레딧에 팔까?", "De medicijnen aan de kolonie leveren of voor 40 000 credits aan de handelaar verkopen?",
      "Dostarczyć leki kolonii czy sprzedać je handlarzowi za 40 000 kredytów?", "Entregar os remédios à colônia ou vendê-los ao comerciante por 40 000 créditos?",
      "Отдать лекарства колонии или продать торговцу за 40 000 кредитов?", "把药交给殖民地，还是以40 000信用点卖给商人？")
a_deliver = L("Deliver it", "سلّمه", "Liefern", "Entregarlas", "Les livrer", "पहुँचा दो", "Consegnarle", "届ける", "전달한다", "Leveren", "Dostarczyć", "Entregar", "Отдать", "送去殖民地")
a_sell = L("Sell it", "بِعه", "Verkaufen", "Venderlas", "Les vendre", "बेच दो", "Venderle", "売る", "판다", "Verkopen", "Sprzedać", "Vender", "Продать", "卖掉")
t_sold = L("The trader's price", "سعر التاجر", "Der Preis des Händlers", "El precio del comerciante", "Le prix du marchand", "व्यापारी का दाम",
           "Il prezzo del mercante", "商人の言い値", "상인의 값", "De prijs van de handelaar", "Cena handlarza", "O preço do comerciante", "Цена торговца", "商人的价钱")
d_deliver = L("The right call. The colony will remember the pilots who came through for them.", "قرار صائب. ستذكر المستعمرة الطيارين الذين وقفوا معها.",
              "Die richtige Wahl. Die Kolonie wird sich an die Piloten erinnern, die für sie durchgekommen sind.", "La decisión correcta. La colonia recordará a los pilotos que llegaron por ella.",
              "Le bon choix. La colonie se souviendra des pilotes qui sont passés pour elle.", "सही फ़ैसला। बस्ती उन पायलटों को याद रखेगी जो उसके लिए पहुँचे।",
              "La scelta giusta. La colonia ricorderà i piloti che sono arrivati per lei.", "正しい判断だ。入植地は自分たちのために突破したパイロットを忘れない。",
              "옳은 결정이다. 정착지는 자기들을 위해 뚫고 온 파일럿들을 기억할 거다.", "De juiste keuze. De kolonie zal de piloten onthouden die voor haar doorkwamen.",
              "Dobra decyzja. Kolonia zapamięta pilotów, którzy się dla niej przebili.", "A decisão certa. A colônia vai lembrar dos pilotos que passaram por ela.",
              "Верное решение. Колония запомнит пилотов, которые прорвались ради неё.", "做得对。殖民地会记住为他们突围的飞行员。")
d_sell = L("Credits are credits. Let's not mention this to the colony.", "الرصيد رصيد. لنترك المستعمرة خارج الموضوع.", "Credits sind Credits. Erzählen wir der Kolonie lieber nichts davon.",
           "Los créditos son créditos. Mejor no se lo contamos a la colonia.", "Des crédits sont des crédits. N'en parlons pas à la colonie.", "क्रेडिट तो क्रेडिट हैं। बस्ती से इसका ज़िक्र न करें।",
           "I crediti sono crediti. Meglio non dirlo alla colonia.", "金は金だ。入植地には黙っておこう。", "돈은 돈이지. 정착지에는 말하지 말자.",
           "Credits zijn credits. Laten we het de kolonie maar niet vertellen.", "Kredyty to kredyty. Lepiej nie mówmy o tym kolonii.", "Créditos são créditos. Melhor não contar à colônia.",
           "Кредиты есть кредиты. Колонии об этом лучше не знать.", "钱就是钱。这事别让殖民地知道。")
d_none = L("No answer? Then it goes to the colony, as promised.", "لا جواب؟ إذن يذهب إلى المستعمرة كما وعدنا.", "Keine Antwort? Dann geht sie an die Kolonie, wie versprochen.",
           "¿Sin respuesta? Entonces va a la colonia, como prometimos.", "Pas de réponse ? Alors elle va à la colonie, comme promis.", "कोई जवाब नहीं? तो वादे के मुताबिक़ बस्ती को जाएगी।",
           "Nessuna risposta? Allora va alla colonia, come promesso.", "返事なしか？なら約束どおり入植地へ送る。", "대답이 없나? 그럼 약속대로 정착지로 간다.",
           "Geen antwoord? Dan gaat ze naar de kolonie, zoals beloofd.", "Brak odpowiedzi? Więc trafi do kolonii, jak obiecano.", "Sem resposta? Então vai para a colônia, como prometido.",
           "Нет ответа? Тогда, как обещано, — колонии.", "不回答？那就按约定送去殖民地。")

ST = "{st}"
END = (100000, 0, 270000)
DEK_END = (6000, 0, 30000)
picket = lambda n: {"type": "fight", "station": ST, "name": "Picket", "quiet": False,
                    "ships": [{"ship": 9, "count": n, "race": "vossk"}, {"ship": 63, "count": 1, "race": "vossk"}]}
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": CAP, "offer": offer,
    "stations": [20, 21, 23, 24, 55, 56, 57, 40, 41, 42, 43, 44],
    "players": [1, 6], "takers": "universe", "chance": 25, "reward": 70000, "startsWhen": "rank >= 4",
    "variables": [{"name": "st", "value": 0}, {"name": "escort", "value": 0}, {"name": "left", "value": 0}, {"name": "saved", "value": 0}],
    "steps": [
        setv("st", "missionstation"),
        dialog((CAP, d1), (CAP, d2)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "Leg one: the mission's orbit. Three runners, spawned once for the squad; two Vossk pickets on the way out."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 3, "race": "terran", "behaviour": "friendly", "name": "Runner",
         "at": "-20000 2000 50000", "hull": "3 + 0.5 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        setv("escort", 1),
        radio(CAP, r_away),
        {"type": "shiproute", "ship": "Runner", "route": "station -20000 2000 50000 / station 40000 6000 160000 / station 100000 0 270000", "speed": 1, "then": "hold"},
        {"type": "waypoint", "station": ST, "at": "100000 0 270000"},
        {"type": "objective", "text": o_escort, "station": ST},
        iff("players >= 2", [radio(CAP, r_role1, "@a[role=1]"), radio(CAP, r_role2, "@a[role=!1]")]),
        {"type": "every", "seconds": 2, "steps": [
            iff("escort == 1 and alive(Runner) == 0", [setv("escort", 0), {"type": "fail", "title": f_lost}])]},
        {"type": "music", "track": "battle"},
        {"type": "parallel", "steps": [
            {"type": "wait", "seconds": 20},
            radio(GHRASS, v_1),
            picket(2),
            {"type": "wait", "seconds": 25},
            radio(GHRASS, v_2),
            picket("1 + floor(players / 2)"),
        ]},
        {"type": "waituntil", "condition": near("Runner", *END, 5000)},
        iff("alive(Runner) >= 3", [{"type": "points", "who": "@a[role=1]", "amount": 3}]),
        setv("left", "alive(Runner)"),
        setv("escort", 0),
        radio(CAP, r_jump),
        {"type": "shipaction", "ship": "Runner", "action": "jump"},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "title", "title": t_through, "subtitle": t_follow, "seconds": 5},
        {"type": "checkpoint", "name": "through_the_picket"},
        {"type": "note", "text": "Leg two: Dekato (22). As many runners as came through; the picket commander follows them."},
        {"type": "goto", "station": 22, "dock": False, "objective": o_meet},
        {"type": "questorbit", "station": 22},
        {"type": "spawn", "who": "@r[orbit=22]", "ship": 15, "count": "max(1, left)", "race": "terran", "behaviour": "friendly", "name": "Runner",
         "at": "60000 0 200000", "hull": "3 + 0.5 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        setv("escort", 1),
        {"type": "shiproute", "ship": "Runner", "route": "station 60000 0 200000 / station 25000 2000 90000 / station 6000 0 30000", "speed": 1, "then": "hold"},
        {"type": "objective", "text": o_bring, "station": 22},
        {"type": "parallel", "steps": [
            {"type": "wait", "seconds": 12},
            radio(CAP, r_followed),
            radio(GHRASS, v_ghrass),
            {"type": "spawn", "who": "@r[orbit=22]", "ship": 63, "count": 1, "race": "vossk", "behaviour": "enemy", "name": "Ghrass",
             "at": "90000 4000 230000", "hull": "2.5 + 0.75 * (players - 1)", "guns": 1.3},
            {"type": "fight", "station": 22, "name": "Picket", "quiet": False, "ships": [{"ship": 9, "count": 2, "race": "vossk"}]},
        ]},
        {"type": "waituntil", "condition": near("Runner", *DEK_END, 4000)},
        setv("saved", "alive(Runner)"),
        setv("escort", 0),
        {"type": "shipaction", "ship": "Runner", "action": "dock"},
        radio(CAP, r_dock),
        {"type": "reward", "credits": "saved * 15000", "title": t_bonus},
        iff("alive(Ghrass) > 0", [{"type": "shipaction", "ship": "Ghrass", "action": "flee", "seconds": 8}]),
        {"type": "questorbit", "station": 22, "on": False},
        {"type": "checkpoint", "name": "delivered"},
        {"type": "goto", "station": 22, "dock": True, "objective": o_dock},
        dialog((CAP, d_end)),
        {"type": "vote", "speaker": CAP, "question": q, "seconds": 30, "answers": [
            {"text": a_deliver, "steps": [{"type": "standing", "race": "terran", "amount": 10}, dialog((CAP, d_deliver))]},
            {"text": a_sell, "steps": [{"type": "reward", "credits": "40000", "title": t_sold}, {"type": "standing", "race": "terran", "amount": -10}, dialog((CAP, d_sell))]},
        ], "none": [{"type": "standing", "race": "terran", "amount": 10}, dialog((CAP, d_none))]},
        {"type": "complete"},
    ],
}
write("blockade_runner", mission, sys.argv[1])
