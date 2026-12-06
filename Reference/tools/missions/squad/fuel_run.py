# Writes Resources/GoF2Base/events/fuel_run.gof2mission.bytes: python -I fuel_run.py <events folder>
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mlib import *

ASH = "terran female Commander Ashby"
JOSS = "terran male Tanker Pilot Joss"
HALE = "terran male Captain Hale"

title = L("Fuel Run", "رحلة الوقود", "Treibstofflauf", "Carrera de combustible", "Ravitaillement", "ईंधन की दौड़", "Corsa del carburante",
          "燃料輸送", "연료 수송", "Brandstofrun", "Kurs z paliwem", "Corrida de combustível", "Топливный рейс", "燃料运送")
offer = L(
    "The battleship Meridian ran dry chasing pirates and now drifts dead in this orbit. My tanker can fill her up, if it gets there. Escort it out, guard it for three minutes while it pumps, and bring it home. A squad keeps the pirates off both ships at once.",
    "نفد وقود البارجة ميريديان أثناء مطاردة القراصنة، وهي الآن تنجرف بلا حراك في هذا المدار. ناقلتي تستطيع تزويدها، إن وصلت. رافقها، واحرسها ثلاث دقائق أثناء الضخ، ثم أعدها. السرب يبعد القراصنة عن السفينتين معًا.",
    "Das Schlachtschiff Meridian ist bei einer Piratenjagd trocken gelaufen und treibt jetzt antriebslos in diesem Orbit. Mein Tanker kann es betanken, wenn er ankommt. Geleite ihn hin, beschütze ihn drei Minuten beim Pumpen und bring ihn heim. Eine Staffel hält die Piraten von beiden Schiffen fern.",
    "El acorazado Meridian se quedó sin combustible persiguiendo piratas y ahora flota a la deriva en esta órbita. Mi petrolero puede repostarlo, si llega. Escóltalo, protégelo tres minutos mientras bombea y tráelo de vuelta. Un escuadrón mantiene a los piratas lejos de las dos naves a la vez.",
    "Le cuirassé Meridian est tombé à sec en chassant des pirates et dérive maintenant, inerte, sur cette orbite. Mon ravitailleur peut le remplir, s'il y arrive. Escorte-le, protège-le trois minutes pendant le pompage et ramène-le. Un escadron tient les pirates loin des deux vaisseaux à la fois.",
    "युद्धपोत मेरिडियन समुद्री डाकुओं का पीछा करते हुए ईंधन से खाली हो गया और अब इस कक्षा में बेजान तैर रहा है। मेरा टैंकर उसे भर सकता है, अगर वहाँ पहुँच जाए। उसे वहाँ तक ले जाओ, ईंधन भरने के तीन मिनट उसकी रक्षा करो, और वापस लाओ। स्क्वॉड हो तो दोनों जहाज़ों से डाकू एक साथ दूर रहते हैं।",
    "La corazzata Meridian è rimasta a secco inseguendo i pirati e ora va alla deriva in quest'orbita. La mia cisterna può rifornirla, se ci arriva. Scortala, proteggila tre minuti mentre pompa e riportala indietro. Una squadriglia tiene i pirati lontani da entrambe le navi.",
    "戦艦メリディアンは海賊を追ううちに燃料が尽き、今はこの軌道を漂っている。俺のタンカーなら給油できる、たどり着ければな。護衛して、給油の三分間守り抜き、連れて帰ってくれ。部隊がいれば両方の船から海賊を遠ざけられる。",
    "전함 메리디언이 해적을 쫓다 연료가 바닥나 지금은 이 궤도를 떠돌고 있다. 내 유조선이 채울 수 있다, 도착만 하면. 호위해서 데려가고, 급유하는 3분 동안 지키고, 다시 데려와라. 편대가 있으면 두 배 모두 해적에게서 지킬 수 있다.",
    "Het slagschip Meridian is drooggevallen tijdens een piratenjacht en drijft nu stil in deze baan. Mijn tanker kan het bijvullen, als hij er komt. Escorteer hem, bescherm hem drie minuten tijdens het pompen en breng hem terug. Een eskader houdt de piraten van beide schepen weg.",
    "Pancernik Meridian wyczerpał paliwo, ścigając piratów, i teraz dryfuje martwy na tej orbicie. Mój tankowiec może go zatankować, jeśli dotrze. Eskortuj go, chroń przez trzy minuty tankowania i sprowadź z powrotem. Eskadra utrzyma piratów z dala od obu statków naraz.",
    "O encouraçado Meridian ficou sem combustível caçando piratas e agora flutua sem energia nesta órbita. Meu petroleiro pode abastecê-lo, se chegar lá. Escolte-o, proteja-o por três minutos enquanto bombeia e traga-o de volta. Um esquadrão mantém os piratas longe das duas naves.",
    "Линкор «Меридиан» выжег всё топливо в погоне за пиратами и теперь дрейфует на этой орбите. Мой танкер может его заправить, если дойдёт. Проведи его, охраняй три минуты, пока идёт перекачка, и верни домой. Звено удержит пиратов от обоих кораблей сразу.",
    "战列舰“子午线”号在追击海盗时燃料耗尽，如今在这条轨道上漂着。我的油轮能给它加满，只要到得了。护送它过去，加油的三分钟里守住它，再把它带回来。有小队就能同时护住两艘船。")
d1 = L("The Meridian drifts at the far side of the orbit with her reactor cold. Her guns still work, barely.",
       "الميريديان تنجرف في الجانب البعيد من المدار ومفاعلها بارد. مدافعها ما زالت تعمل، بالكاد.",
       "Die Meridian treibt auf der anderen Seite des Orbits, ihr Reaktor ist kalt. Ihre Geschütze funktionieren noch, gerade so.",
       "El Meridian flota al otro lado de la órbita con el reactor frío. Sus cañones aún funcionan, a duras penas.",
       "Le Meridian dérive de l'autre côté de l'orbite, réacteur froid. Ses canons marchent encore, à peine.",
       "मेरिडियन कक्षा के दूसरे छोर पर ठंडे रिएक्टर के साथ तैर रहा है। उसकी तोपें अब भी चलती हैं, बस किसी तरह।",
       "La Meridian va alla deriva dall'altra parte dell'orbita, col reattore freddo. I suoi cannoni funzionano ancora, a malapena.",
       "メリディアンは軌道の反対側で、炉が冷えたまま漂っている。砲はまだ動く、かろうじてな。",
       "메리디언은 원자로가 식은 채 궤도 반대편에 떠 있다. 함포는 아직 움직인다, 겨우.",
       "De Meridian drijft aan de andere kant van de baan met een koude reactor. Haar geschut werkt nog, net aan.",
       "Meridian dryfuje po drugiej stronie orbity z zimnym reaktorem. Działa jeszcze działają, ledwo.",
       "O Meridian flutua do outro lado da órbita com o reator frio. Os canhões ainda funcionam, por pouco.",
       "«Меридиан» дрейфует на дальней стороне орбиты с холодным реактором. Орудия ещё работают, еле-еле.",
       "子午线号在轨道另一端漂着，反应堆是冷的。它的炮还能用，勉强而已。")
d2 = L("The tanker needs three minutes alongside her. Three minutes is a long time with pirates watching.",
       "الناقلة تحتاج ثلاث دقائق بجانبها. وثلاث دقائق وقت طويل والقراصنة يراقبون.",
       "Der Tanker braucht drei Minuten längsseits. Drei Minuten sind lang, wenn Piraten zusehen.",
       "El petrolero necesita tres minutos a su lado. Tres minutos son mucho con piratas mirando.",
       "Le ravitailleur a besoin de trois minutes bord à bord. Trois minutes, c'est long sous l'œil des pirates.",
       "टैंकर को उसके बगल में तीन मिनट चाहिए। डाकुओं की नज़र में तीन मिनट बहुत लंबा समय है।",
       "La cisterna ha bisogno di tre minuti affiancata. Tre minuti sono tanti con i pirati che guardano.",
       "タンカーは横付けで三分必要だ。海賊が見ている中での三分は長いぞ。",
       "유조선은 옆에 붙어서 3분이 필요하다. 해적이 지켜보는 3분은 길다.",
       "De tanker heeft drie minuten langszij nodig. Drie minuten is lang als er piraten toekijken.",
       "Tankowiec potrzebuje trzech minut burta w burtę. Trzy minuty to długo, gdy piraci patrzą.",
       "O petroleiro precisa de três minutos ao lado dele. Três minutos é muito tempo com piratas olhando.",
       "Танкеру нужно три минуты борт к борту. Три минуты — долго, когда смотрят пираты.",
       "油轮得靠在它旁边三分钟。被海盗盯着的三分钟可不短。")
o_launch = L("Launch and escort the tanker", "انطلق ورافق الناقلة", "Starte und geleite den Tanker", "Despega y escolta al petrolero", "Décolle et escorte le ravitailleur",
             "उड़ान भरो और टैंकर को ले चलो", "Decolla e scorta la cisterna", "発進してタンカーを護衛せよ", "출격해서 유조선을 호위하라", "Vertrek en escorteer de tanker",
             "Wystartuj i eskortuj tankowiec", "Decole e escolte o petroleiro", "Взлетай и сопровождай танкер", "起飞护送油轮")
r_away = L("Tanker launching. Take us to the Meridian.", "الناقلة تنطلق. خذنا إلى الميريديان.", "Tanker startet. Bring uns zur Meridian.", "Petrolero despegando. Llévanos al Meridian.",
           "Ravitailleur au départ. Emmène-nous au Meridian.", "टैंकर रवाना। हमें मेरिडियन तक ले चलो।", "Cisterna in partenza. Portaci alla Meridian.", "タンカー発進。メリディアンまで頼む。",
           "유조선 출발. 메리디언까지 데려다 줘.", "Tanker vertrekt. Breng ons naar de Meridian.", "Tankowiec startuje. Zaprowadź nas do Meridiana.", "Petroleiro decolando. Leve-nos ao Meridian.",
           "Танкер пошёл. Веди нас к «Меридиану».", "油轮起飞。带我们去子午线号。")
o_escort = L("Escort the tanker to the Meridian", "رافق الناقلة إلى الميريديان", "Geleite den Tanker zur Meridian", "Escolta al petrolero hasta el Meridian",
             "Escorte le ravitailleur jusqu'au Meridian", "टैंकर को मेरिडियन तक पहुँचाओ", "Scorta la cisterna fino alla Meridian", "タンカーをメリディアンまで護衛せよ",
             "유조선을 메리디언까지 호위하라", "Escorteer de tanker naar de Meridian", "Eskortuj tankowiec do Meridiana", "Escolte o petroleiro até o Meridian",
             "Доведи танкер до «Меридиана»", "护送油轮到子午线号")
r_role1 = L("You fly close guard on the tanker. It's slow, and it burns beautifully.", "أنت تحرس الناقلة عن قرب. إنها بطيئة، وتحترق بشكل رائع.",
            "Du fliegst Nahschutz für den Tanker. Er ist langsam und brennt wunderschön.", "Tú vas pegado al petrolero. Es lento y arde de maravilla.",
            "Toi, tu restes collé au ravitailleur. Il est lent, et il brûle magnifiquement.", "तुम टैंकर के पास पहरा दो। वह धीमा है, और बड़ी ख़ूबसूरती से जलता है।",
            "Tu stai attaccato alla cisterna. È lenta, e brucia magnificamente.", "お前はタンカーの直衛だ。遅いし、見事によく燃える。",
            "너는 유조선 근접 호위다. 느리고, 아주 잘 탄다.", "Jij vliegt dicht bij de tanker. Hij is traag en brandt prachtig.",
            "Ty osłaniasz tankowiec z bliska. Jest wolny i pięknie się pali.", "Você faz a guarda de perto do petroleiro. Ele é lento e queima lindamente.",
            "Ты прикрываешь танкер вплотную. Он медленный и горит превосходно.", "你贴身护卫油轮。它很慢，烧起来也很漂亮。")
r_role2 = L("The rest of you, sweep the route ahead. The pirates know we're coming.", "أما البقية فامسحوا الطريق أمامنا. القراصنة يعرفون أننا قادمون.",
            "Der Rest räumt die Route vor uns. Die Piraten wissen, dass wir kommen.", "Los demás, limpiad la ruta por delante. Los piratas saben que vamos.",
            "Les autres, nettoyez la route devant. Les pirates savent qu'on arrive.", "बाकी सब आगे का रास्ता साफ़ करो। डाकू जानते हैं कि हम आ रहे हैं।",
            "Voi altri, ripulite la rotta davanti. I pirati sanno che arriviamo.", "残りは前方の航路を掃除しろ。海賊は俺たちが来るのを知っている。",
            "나머지는 앞쪽 경로를 쓸어라. 해적들은 우리가 오는 걸 알고 있다.", "De rest veegt de route vooruit schoon. De piraten weten dat we komen.",
            "Reszta oczyszcza trasę przed nami. Piraci wiedzą, że lecimy.", "O resto, varra a rota à frente. Os piratas sabem que estamos indo.",
            "Остальные — зачистите путь впереди. Пираты знают, что мы идём.", "其余人去清扫前方航线。海盗知道我们要来。")
p_1 = L("A tanker and a dead battleship. Payday, boys!", "ناقلة وبارجة ميتة. يوم الدفع يا شباب!", "Ein Tanker und ein totes Schlachtschiff. Zahltag, Jungs!",
        "Un petrolero y un acorazado muerto. ¡Día de paga, chicos!", "Un ravitailleur et un cuirassé mort. Jour de paie, les gars !", "एक टैंकर और एक मरा हुआ युद्धपोत। आज कमाई का दिन है, साथियो!",
        "Una cisterna e una corazzata morta. Giorno di paga, ragazzi!", "タンカーに死んだ戦艦か。給料日だぜ、野郎ども！", "유조선에 죽은 전함이라. 월급날이다, 얘들아!",
        "Een tanker en een dood slagschip. Betaaldag, jongens!", "Tankowiec i martwy pancernik. Wypłata, chłopaki!", "Um petroleiro e um encouraçado morto. Dia de pagamento, rapazes!",
        "Танкер и мёртвый линкор. Получка, парни!", "一艘油轮加一艘死战列舰。发财日到了，伙计们！")
f_tanker = L("The tanker was destroyed.", "دُمّرت الناقلة.", "Der Tanker wurde zerstört.", "El petrolero fue destruido.", "Le ravitailleur a été détruit.",
             "टैंकर नष्ट हो गया।", "La cisterna è stata distrutta.", "タンカーが撃沈された。", "유조선이 파괴되었다.", "De tanker is vernietigd.",
             "Tankowiec został zniszczony.", "O petroleiro foi destruído.", "Танкер уничтожен.", "油轮被摧毁了。")
f_ship = L("The Meridian was destroyed.", "دُمّرت الميريديان.", "Die Meridian wurde zerstört.", "El Meridian fue destruido.", "Le Meridian a été détruit.",
           "मेरिडियन नष्ट हो गया।", "La Meridian è stata distrutta.", "メリディアンが撃沈された。", "메리디언이 파괴되었다.", "De Meridian is vernietigd.",
           "Meridian został zniszczony.", "O Meridian foi destruído.", "«Меридиан» уничтожен.", "子午线号被摧毁了。")
r_pump = L("Alongside. Pumping now. Three minutes, don't let them near the hoses.", "بجانبها. نضخ الآن. ثلاث دقائق، لا تدعهم يقتربون من الخراطيم.",
           "Längsseits. Pumpen läuft. Drei Minuten, lasst sie nicht an die Schläuche.", "Al costado. Bombeando. Tres minutos, que no se acerquen a las mangueras.",
           "Bord à bord. Pompage en cours. Trois minutes, ne les laissez pas approcher des tuyaux.", "बगल में। अब पंप कर रहे हैं। तीन मिनट, उन्हें पाइपों के पास मत आने देना।",
           "Affiancati. Pompaggio in corso. Tre minuti, non fateli avvicinare ai tubi.", "横付け完了。給油開始。三分間、ホースに近づけるな。",
           "옆에 붙었다. 급유 시작. 3분이다, 호스 근처에 오지 못하게 해.", "Langszij. Aan het pompen. Drie minuten, hou ze weg van de slangen.",
           "Burta w burtę. Pompujemy. Trzy minuty, nie dopuść ich do węży.", "Lado a lado. Bombeando. Três minutos, não deixe que cheguem perto das mangueiras.",
           "Борт к борту. Качаем. Три минуты, не подпускай их к шлангам.", "已靠上。开始泵油。三分钟，别让他们靠近油管。")
t_refuel = L("Refuelling", "التزود بالوقود", "Betankung", "Repostando", "Ravitaillement", "ईंधन भराई", "Rifornimento", "給油中", "급유 중", "Bijtanken",
             "Tankowanie", "Abastecendo", "Заправка", "加油中")
o_guard = L("Guard the tanker and the Meridian while they refuel", "احرس الناقلة والميريديان أثناء التزود بالوقود", "Beschütze Tanker und Meridian während der Betankung",
            "Protege al petrolero y al Meridian mientras repostan", "Protège le ravitailleur et le Meridian pendant le ravitaillement", "ईंधन भरते समय टैंकर और मेरिडियन की रक्षा करो",
            "Proteggi la cisterna e la Meridian durante il rifornimento", "給油中のタンカーとメリディアンを守れ", "급유하는 동안 유조선과 메리디언을 지켜라",
            "Bescherm de tanker en de Meridian tijdens het tanken", "Chroń tankowiec i Meridiana podczas tankowania", "Proteja o petroleiro e o Meridian durante o abastecimento",
            "Охраняй танкер и «Меридиан» во время заправки", "在加油期间守护油轮和子午线号")
p_2 = L("They're pumping! Hit the tanker before that monster wakes up!", "إنهم يضخّون! اضربوا الناقلة قبل أن يستيقظ ذلك الوحش!", "Die pumpen! Erwischt den Tanker, bevor das Monster aufwacht!",
        "¡Están bombeando! ¡Dadle al petrolero antes de que despierte ese monstruo!", "Ils pompent ! Frappez le ravitailleur avant que ce monstre se réveille !",
        "वे पंप कर रहे हैं! उस दानव के जागने से पहले टैंकर को मारो!", "Stanno pompando! Colpite la cisterna prima che quel mostro si svegli!", "給油してやがる！化け物が目を覚ます前にタンカーをやれ！",
        "급유 중이다! 저 괴물이 깨어나기 전에 유조선을 쳐!", "Ze pompen! Raak de tanker voor dat monster wakker wordt!", "Pompują! Walić w tankowiec, zanim ten potwór się obudzi!",
        "Eles estão bombeando! Acertem o petroleiro antes que aquele monstro acorde!", "Качают! Бей танкер, пока это чудовище не проснулось!", "他们在加油！趁那个怪物醒来前打掉油轮！")
r_hale = L("Reactor warm. Guns coming online. Thank you, pilots. The Meridian is jumping out.", "المفاعل دافئ. المدافع تعمل. شكرًا أيها الطيارون. الميريديان تقفز الآن.",
           "Reaktor warm. Geschütze fahren hoch. Danke, Piloten. Die Meridian springt.", "Reactor caliente. Cañones en línea. Gracias, pilotos. El Meridian salta.",
           "Réacteur chaud. Canons en ligne. Merci, pilotes. Le Meridian saute.", "रिएक्टर गर्म। तोपें चालू हो रही हैं। धन्यवाद, पायलटो। मेरिडियन जंप कर रहा है।",
           "Reattore caldo. Cannoni operativi. Grazie, piloti. La Meridian salta.", "炉、点火。砲、起動。感謝する、パイロット諸君。メリディアンは跳躍する。",
           "원자로 가동. 함포 작동. 고맙다, 파일럿들. 메리디언은 점프한다.", "Reactor warm. Geschut komt online. Bedankt, piloten. De Meridian springt.",
           "Reaktor rozgrzany. Działa włączone. Dziękuję, piloci. Meridian skacze.", "Reator aquecido. Canhões online. Obrigado, pilotos. O Meridian está saltando.",
           "Реактор прогрет. Орудия в строю. Спасибо, пилоты. «Меридиан» уходит в прыжок.", "反应堆升温。火炮上线。谢谢你们，飞行员。子午线号跃迁离开。")
r_home = L("Tanks empty, heart full. Now get me home.", "الخزانات فارغة والقلب ممتلئ. الآن أعدني إلى الديار.", "Tanks leer, Herz voll. Jetzt bring mich heim.",
           "Tanques vacíos, corazón lleno. Ahora llévame a casa.", "Réservoirs vides, cœur plein. Maintenant ramène-moi.", "टंकियाँ ख़ाली, दिल भरा हुआ। अब मुझे घर ले चलो।",
           "Serbatoi vuoti, cuore pieno. Ora riportami a casa.", "タンクは空、心は満タン。さあ連れて帰ってくれ。", "탱크는 비었고 마음은 꽉 찼다. 이제 집에 데려다 줘.",
           "Tanks leeg, hart vol. Breng me nu naar huis.", "Zbiorniki puste, serce pełne. Teraz zabierz mnie do domu.", "Tanques vazios, coração cheio. Agora me leve para casa.",
           "Баки пусты, сердце полно. Теперь домой.", "油箱空了，心里满了。现在送我回家。")
o_home = L("Bring the tanker home", "أعد الناقلة إلى المحطة", "Bring den Tanker heim", "Lleva el petrolero a casa", "Ramène le ravitailleur", "टैंकर को घर ले आओ",
           "Riporta a casa la cisterna", "タンカーを帰還させよ", "유조선을 귀환시켜라", "Breng de tanker naar huis", "Sprowadź tankowiec do domu", "Traga o petroleiro para casa",
           "Верни танкер домой", "把油轮送回家")
o_dock = L("Dock for your pay", "ارسُ لتقبض أجرك", "Docke für deine Bezahlung", "Atraca para cobrar", "Amarre-toi pour ta paie", "भुगतान के लिए डॉक करो",
           "Attracca per la paga", "報酬を受け取りに着艦せよ", "보수를 받으러 도킹하라", "Leg aan voor je loon", "Zadokuj po zapłatę", "Atraque para receber",
           "Пристыкуйся за оплатой", "对接领取报酬")
d_end = L("The Meridian is back on patrol and the Navy owes me a favour. Here's your share of it.", "عادت الميريديان إلى الدورية والبحرية مدينة لي بمعروف. هذا نصيبك منه.",
          "Die Meridian ist wieder auf Patrouille, und die Flotte schuldet mir einen Gefallen. Hier ist dein Anteil.", "El Meridian vuelve a patrullar y la Armada me debe un favor. Aquí tienes tu parte.",
          "Le Meridian reprend sa patrouille et la Marine me doit une faveur. Voici ta part.", "मेरिडियन फिर गश्त पर है और नौसेना पर मेरा एक एहसान है। यह रहा तुम्हारा हिस्सा।",
          "La Meridian è di nuovo di pattuglia e la Marina mi deve un favore. Ecco la tua parte.", "メリディアンは哨戒に戻り、海軍には貸しができた。これがお前の取り分だ。",
          "메리디언은 다시 초계에 나섰고 해군은 내게 빚을 졌다. 이건 네 몫이다.", "De Meridian is weer op patrouille en de vloot staat bij me in het krijt. Hier is jouw deel.",
          "Meridian wrócił na patrol, a flota ma u mnie dług. Oto twoja działka.", "O Meridian voltou à patrulha e a Marinha me deve um favor. Aqui está sua parte.",
          "«Меридиан» снова в дозоре, и флот мне должен. Вот твоя доля.", "子午线号重新开始巡逻，海军欠我一个人情。这是你的那份。")
t_wave = L("Another wave held off", "صددنا موجة أخرى", "Wieder eine Welle abgewehrt", "Otra oleada contenida", "Encore une vague repoussée", "एक और लहर रोकी",
           "Un'altra ondata respinta", "また一波しのいだ", "또 한 파를 막아냈다", "Weer een golf afgeslagen", "Kolejna fala odparta", "Mais uma onda contida",
           "Ещё одна волна отбита", "又挡住了一波")

ST = "{st}"
MER = (120000, -5000, 260000)
SIDE = (114000, -4000, 252000)
mission = {
    "format": "gof2mission", "kind": "mission", "title": title, "client": ASH, "offer": offer,
    "stations": [75, 76, 77, 79, 20, 22, 24, 40, 42, 44, 65, 67, 69, 80, 82, 84, 85, 87, 89, 90, 92, 94],
    "players": [1, 6], "takers": "any", "chance": 25, "reward": 60000, "startsWhen": "rank >= 3",
    "variables": [{"name": "st", "value": 0}, {"name": "guard", "value": 0}, {"name": "wave", "value": 0}],
    "steps": [
        setv("st", "missionstation"),
        dialog((ASH, d1), (ASH, d2)),
        {"type": "goto", "station": ST, "dock": False, "objective": o_launch},
        {"type": "questorbit", "station": ST},
        {"type": "note", "text": "The tanker and the battleship are spawned once for the squad; the battleship holds still until it is refuelled."},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 14, "count": 1, "race": "terran", "behaviour": "friendly", "name": "Meridian",
         "at": " ".join(map(str, MER)), "hull": "3 + 1 * (players - 1)"},
        {"type": "spawn", "who": "@r[orbit={st}]", "ship": 15, "count": 1, "race": "terran", "behaviour": "friendly", "name": "Tanker",
         "at": "0 2000 30000", "hull": "3 + 0.75 * (players - 1)"},
        {"type": "wait", "seconds": 3},
        {"type": "shipaction", "ship": "Meridian", "action": "hold"},
        setv("guard", 1),
        {"type": "every", "seconds": 2, "steps": [
            iff("guard >= 1 and alive(Tanker) == 0", [setv("guard", 0), {"type": "fail", "title": f_tanker}]),
            iff("guard == 1 and alive(Meridian) == 0", [setv("guard", 0), {"type": "fail", "title": f_ship}]),
        ]},
        radio(JOSS, r_away),
        {"type": "shiproute", "ship": "Tanker", "route": "station 0 2000 30000 / station 60000 0 150000 / station " + " ".join(map(str, SIDE)), "speed": 1, "then": "hold"},
        {"type": "waypoint", "station": ST, "at": " ".join(map(str, SIDE))},
        {"type": "objective", "text": o_escort, "station": ST},
        iff("players >= 2", [radio(ASH, r_role1, "@a[role=1]"), radio(ASH, r_role2, "@a[role=!1]")]),
        {"type": "music", "track": "battle"},
        {"type": "parallel", "steps": [
            {"type": "wait", "seconds": 18},
            radio("pirate", p_1),
            {"type": "fight", "station": ST, "name": "Raider", "quiet": False,
             "ships": [{"ship": 2, "count": "1 + floor(players / 2)", "race": "pirate"}, {"ship": 32, "count": 1, "race": "pirate"}]},
        ]},
        {"type": "waituntil", "condition": near("Tanker", *SIDE, 5000)},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "checkpoint", "name": "alongside"},
        radio(JOSS, r_pump),
        {"type": "timer", "seconds": 180, "label": t_refuel},
        {"type": "objective", "text": o_guard, "station": ST},
        {"type": "repeat", "count": 3, "as": "wave", "steps": [
            iff("wave == 1", [radio("pirate", p_2)]),
            {"type": "spawn", "who": "@alive[orbit={st}]", "ship": 2, "count": "1 + wave", "race": "pirate", "behaviour": "enemy", "name": "Raider",
             "at": "160000 8000 320000"},
            {"type": "spawn", "who": "@r[orbit={st}]", "ship": 23, "count": "floor((wave + 1) / 2)", "race": "pirate", "behaviour": "enemy", "name": "Raider",
             "at": "70000 -10000 330000"},
            {"type": "wait", "seconds": 2},
            {"type": "shipattack", "ship": "Raider", "target": "ship Tanker"},
            {"type": "wait", "seconds": 58},
            iff("alive(Tanker) > 0", [{"type": "points", "who": "@a[role=1]", "amount": 1}, {"type": "reward", "credits": "6000", "title": t_wave}]),
        ]},
        {"type": "timer", "stop": True},
        setv("guard", 2),
        radio(HALE, r_hale),
        {"type": "shipaction", "ship": "Meridian", "action": "jump"},
        {"type": "checkpoint", "name": "refuelled"},
        radio(JOSS, r_home),
        {"type": "shiproute", "ship": "Tanker", "route": "station " + " ".join(map(str, SIDE)) + " / station 50000 2000 120000 / station 0 2000 30000", "speed": 1.2, "then": "hold"},
        {"type": "waypoint", "station": ST, "at": "0 2000 30000"},
        {"type": "objective", "text": o_home, "station": ST},
        {"type": "waituntil", "condition": near("Tanker", 0, 2000, 30000, 5000)},
        setv("guard", 0),
        {"type": "shipaction", "ship": "Tanker", "action": "dock"},
        {"type": "waypoint", "station": ST, "at": ""},
        {"type": "questorbit", "station": ST, "on": False},
        {"type": "goto", "station": ST, "dock": True, "objective": o_dock},
        dialog((ASH, d_end)),
        {"type": "standing", "race": "terran", "amount": 5},
        {"type": "complete"},
    ],
}
write("fuel_run", mission, sys.argv[1])
