namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private static readonly Dictionary<string, (string En, string Ch, string Jp)> WeaponNotes =
        new()
        {
            ["amb17"] = (
                "The AMB-17 is a compact Russian rifle chambered in 9x39 mm. It was designed for suppressed fire in confined spaces. The heavy subsonic projectile travels in a pronounced arc, making range estimation especially important beyond short distances.",
                "AMB-17 是一款俄罗斯紧凑型步枪，使用 9×39 毫米弹药。它针对狭小空间内的低噪声射击而设计。沉重的亚音速弹头飞行轨迹弯曲，射程拉长时尤其考验射手对距离的判断。",
                "AMB-17はロシアの小型自動小銃。狭い場所での消音射撃を想定し、9×39mm弾を使用する。重量のある亜音速弾は弾道の落差が大きく、距離が伸びるほど正確な測距が求められる。"
            ),
            ["banshee57"] = (
                "The CMMG Banshee 5.7 is a compact American firearm built around the 5.7x28 mm cartridge. Its radial-delayed blowback action uses angled bolt lugs to slow the opening of the action. The familiar AR layout keeps the controls within easy reach.",
                "CMMG Banshee 5.7 是一款采用 5.7×28 毫米弹药的美国紧凑型武器。它采用径向延迟反冲原理，借助枪机闭锁凸笋的斜面延缓开锁。操纵件沿用了射手熟悉的 AR 布局。",
                "CMMG Banshee 5.7は5.7×28mm弾を使用する米国製の小型銃。ボルトの傾斜したラグを利用して開放を遅らせるラジアルディレードブローバック方式を採用している。操作系はAR系の配置を踏襲する。"
            ),
            ["hk437"] = (
                "Heckler & Koch developed the HK437 from the HK433 family for the .300 Blackout cartridge. A short-stroke gas piston drives a rotating bolt. The charging handle sits well forward on the receiver, within reach of the support hand, and stays put as the rifle cycles. The compact layout makes the rifle easy to handle in confined spaces.",
                "黑克勒-科赫以 HK433 系列为基础，围绕 .300 Blackout 弹药研制了 HK437。该枪采用短行程活塞导气和回转枪机闭锁。拉机柄位于机匣前部，便于辅助手操作，射击时不会随枪机往复运动。紧凑的枪身适合在狭窄空间内转向和移动。",
                "H&KがHK433をベースに.300 Blackout弾用に開発した小型突撃銃。ショートストロークガスピストンと回転ボルトを採用している。レシーバー前方のコッキングハンドルは支持手で操作しやすく、射撃中も前後に動かない。取り回しがよく、狭い場所での移動に適している。"
            ),
            ["rm277"] = (
                "General Dynamics developed the RM277 for the US Army’s Next Generation Squad Weapon competition. Its bullpup layout places the action behind the trigger, keeping the rifle relatively short while retaining a long bore. It fires the 6.8x51 cartridge. The measured pace of automatic fire gives each shot a distinct beat.",
                "通用动力为美国陆军下一代班组武器计划研制的 6.8×51 毫米步枪。RM277 采用无托布局，将自动机布置在扳机后方，在控制全枪长度的同时保留了较长的枪管。全自动射击节奏较缓，连射时能清楚感受到每一发的后坐。",
                "米陸軍の次世代分隊火器計画に向けてジェネラル・ダイナミクスが開発した6.8×51mm小銃。作動機構を引き金の後方に置くブルパップ方式により、銃身長を確保しながら全長を抑えている。連射速度は比較的低く、フルオートでも一発ごとの反動がはっきりと伝わる。"
            ),
            ["p30l_main"] = (
                "The P30L is the long-slide member of Heckler & Koch’s P30 family. This hammer-fired 9x19 pistol pairs a light polymer frame with a deeply contoured grip. The longer top end extends the sight radius and shifts the balance forward. The controls on both sides of the frame are accessible with either hand.",
                "P30L 是黑克勒-科赫 P30 系列的长套筒型，使用 9×19 毫米弹药，采用外露击锤击发。聚合物底把较轻，握把上明显的指槽贴合手指。加长的上部结构延长了瞄准基线，也使重心略向前移。底把两侧均设有操作机构，便于左右手使用。",
                "H&K P30シリーズのロングスライドモデル。9×19mm弾を使用する露出ハンマー式の自動拳銃で、軽量なポリマーフレームと指に沿って深く成形されたグリップが特徴。照準線が長く、重心はやや前寄りにある。左右どちらの手でも操作しやすい設計となっている。"
            ),
            ["wildey_main"] = (
                "The Wildey was conceived as a large semi-automatic hunting pistol. Its broad frame, long ribbed upper profile and exposed hammer give it a distinctive silhouette. This example is chambered in .50 AE. Much of its weight sits ahead of the firing hand, making it steady on aim but slow to swing between targets.",
                "Wildey 的设计初衷是打造一把用于狩猎的大型半自动手枪。宽厚的底把、沿枪身上方延伸的长肋和外露击锤构成了极具辨识度的轮廓。这一版本使用 .50 AE 弹药。全枪重量多集中在握持点前方，举枪瞄准时较为沉稳，快速转移目标则更费力。",
                "狩猟用に設計された大型自動拳銃。幅広いフレーム、銃身上部に長く伸びるリブ、露出したハンマーが独特の輪郭を作り出している。この個体は.50 AE弾を使用する。重量が射手の手より前に集中するため、狙いを定めやすい反面、素早い目標の切り替えには力を要する。"
            ),
            ["p08"] = (
                "Georg Luger’s P08 entered German military service in 1908. The steeply angled grip and exposed toggle distinguish it from most 9x19 pistols. After a short rearward movement, the joint breaks upward like a bending knee, opening the action to extract the spent case.",
                "格奥尔格·鲁格设计的 P08 于 1908 年列装德军。大倾角握把和外露的肘节机构使它在众多 9×19 毫米手枪中格外醒目。射击后，枪管与枪机一同短暂后坐，肘节随即向上折起，如同弯曲的膝盖，带动枪机开锁退壳。",
                "ゲオルク・ルガーが設計し、1908年にドイツ軍が採用した9×19mm自動拳銃。大きく傾斜したグリップと露出したトグルが目を引く。発射直後に銃身と遊底がわずかに後退し、膝を曲げるようにトグルが上へ折れて閉鎖が解かれる。"
            ),
            ["detonics_main"] = (
                "Detonics built the Combat Master to carry the .45 ACP cartridge in a much smaller 1911. Both the grip and the slide are shortened, and the back of the slide slopes down sharply toward the hammer. The compact proportions make it easy to carry, though there is little room for the lower fingers of the firing hand.",
                "Detonics 将全尺寸 1911 的套筒和握把一并缩短，制成了适合隐蔽携行的 Combat Master。它仍使用 .45 ACP 弹药，套筒尾部向击锤方向明显下切。短握把减少了携行时的凸起，也留给无名指和小指更少的握持空间。",
                "Detonicsが1911のスライドとグリップを切り詰め、携帯性を高めた小型拳銃。.45 ACP弾を使用し、ハンマーに向かって大きく切り下げられたスライド後部が特徴。衣服の下に収まりやすい一方、握った時に小指を置く余裕は少ない。"
            ),
            ["contender"] = (
                "The Thompson/Center Contender is a single-shot pistol developed for hunting and target shooting. Squeezing the spur beneath the trigger guard releases the action so the barrel can tip forward. This version fires 7.62x51 ammunition. The pistol must be opened and reloaded by hand after every shot.",
                "汤普森中心公司为狩猎和靶场射击设计的单发手枪。向后压动扳机护圈下方的突起即可解锁，让枪管向前下方折开，露出弹膛。这一版本发射 7.62×51 毫米弹药，每射击一次都要手动开膛重新装填。",
                "狩猟と標的射撃のために開発されたトンプソン・センターの単発拳銃。用心金の下にある突起を引くと閉鎖が解け、銃身を前に折って薬室を開けられる。このモデルは7.62×51mm弾を使用し、一発ごとに手作業で装填する。"
            ),
            ["mk23_main"] = (
                "Heckler & Koch designed the Mark 23 around the demanding endurance and accuracy trials of the US Special Operations Command. This .45 ACP service pistol is unusually large, even by full-size standards. Its weight and long sight radius reward a deliberate hold, particularly when shooting at longer distances.",
                "黑克勒-科赫为美国特种作战司令部的严苛耐久性与精度测试研制了 Mark 23。这把 .45 ACP 军用手枪即使与其他全尺寸手枪相比也显得相当庞大。沉重的枪身和较长的瞄准基线有利于稳定瞄准，在较远距离上尤其明显。",
                "米特殊作戦軍が求めた厳しい耐久性と命中精度を満たすためにH&Kが開発した.45 ACP自動拳銃。フルサイズの軍用拳銃の中でもひときわ大きい。重量のある銃体と長い照準線は、遠くの標的をじっくり狙う場面で強みを発揮する。"
            ),
            ["delta_qbz"] = (
                "The QBZ-95 was one of the first Chinese service rifles chambered for the 5.8x42 cartridge. Placing the action behind the pistol grip leaves a full-length bore in a compact rifle. The high sight line and the position of the controls give it a distinctive handling feel, especially during reloads.",
                "QBZ-95 是中国较早大规模列装的 5.8×42 毫米制式步枪之一。无托结构把自动机移到握把后方，在较短的枪身内保留了全长枪管。较高的瞄准线和靠后的供弹位置使它的操作手感独具一格，换弹时尤其明显。",
                "中国軍が早期に広く採用した5.8×42mm小銃の一つ。作動機構をグリップの後方に配置し、銃身長を保ちながら全長を短くしている。照準線が高く、給弾位置が手元より後ろにあるため、特に再装填の際に独特の取り回しを感じる。"
            ),
            ["delta_bow"] = (
                "A modern compound bow stores energy in its flexing limbs. As the archer nears full draw, the cams reduce the force needed to hold the string back, leaving more time to settle the aim. A longer draw sends the arrow away faster. The quiet release gives little warning, but the arrow takes time to reach a distant target.",
                "现代复合弓依靠弓片弯曲储存能量。拉弦接近满弓时，偏心轮会降低维持拉力所需的力量，让射手有更多时间稳定瞄准。拉弓越充分，箭矢离弦时的速度越高。放箭声很轻，但射向远处的箭矢仍需一段时间才能抵达目标。",
                "しなる弓の両端にエネルギーを蓄える現代の複合弓。引き切る直前に偏心カムの働きで保持に必要な力が小さくなり、落ち着いて狙いを定められる。十分に引くほど矢の初速は高まる。発射音は小さいが、遠くの標的に届くまでには時間がかかる。"
            ),
            ["k_main"] = (
                "The Kimber Custom TLE/RL II is a full-size .45 ACP pistol in the 1911 tradition. Its steel frame gives it a substantial feel, and the fine checkering along the front of the grip helps keep the hand in place. The trigger moves straight back with a short, distinct break.",
                "Kimber Custom TLE/RL II 是沿袭 1911 设计的全尺寸 .45 ACP 手枪。钢制底把使枪身颇有分量，握把前缘细密的格纹有助于在连续射击时保持握姿。扳机沿直线向后移动，击发点清晰。",
                "1911の設計を受け継ぐキンバーのフルサイズ.45 ACP拳銃。スチールフレームにはずっしりとした重みがあり、グリップ前面の細かな格子模様が手の滑りを抑える。引き金はまっすぐ後ろに動き、切れがよい。"
            ),
            ["l_main"] = (
                "The LAPD version of Kimber’s TLE/RL II reflects the long association between the 1911 and American police tactical units. It retains the narrow profile and single-action operation of the original design. The dark finish and department markings distinguish this .45 ACP pistol from the rest of the series.",
                "这款带有洛杉矶警察局标记的 Kimber TLE/RL II 延续了美国警务战术单位使用 1911 的传统。它发射 .45 ACP 弹药，保留了纤细的握持轮廓和单动击发机构。深色表面与警局铭文是辨认这一版本的主要特征。",
                "ロサンゼルス市警の刻印が入ったキンバーTLE/RL II。米国の警察特殊部隊と1911の長い関わりを物語る一挺で、細身のグリップとシングルアクション機構を受け継いでいる。暗い色調の仕上げに市警の刻印が映える。"
            ),
            ["s_main"] = (
                "Kimber’s Stainless TLE/RL II wears a satin finish that leaves the grain of the metal visible. Beneath the bright exterior is a full-size, single-action 1911 chambered in .45 ACP. The weight of the steel frame helps the pistol settle back on target after each shot.",
                "Kimber TLE/RL II 不锈钢型采用缎面处理，银色表面仍可看见细腻的金属纹理。枪身内部沿用全尺寸 1911 的单动机构，发射 .45 ACP 弹药。钢制底把的分量有助于枪口在射击后平稳回落。",
                "ステンレスの地肌に細かな研磨目が残るサテン仕上げのTLE/RL II。銀色の外装の内側には、フルサイズ1911のシングルアクション機構が収まる。.45 ACP弾を使用し、鋼製フレームの重みが発射後の照準の戻りを助ける。"
            ),
            ["c_main"] = (
                "STI and Taran Tactical Innovations developed the 2011 Combat Master as a competition pistol. Its broad grip and modular frame surround a single-action mechanism derived from the 1911. Deep cuts along the slide expose flashes of bronze as the pistol cycles. It is chambered in 9x19.",
                "STI 与 Taran Tactical Innovations 合作打造的 2011 Combat Master 是一把 9×19 毫米竞赛手枪。宽大的握把与模块化底把内保留了源自 1911 的单动击发机构。套筒两侧的深切槽让古铜色金属在往复运动间若隐若现。",
                "STIとTaran Tactical Innovationsが共同開発した9×19mm競技用拳銃。幅広いグリップとモジュラー式フレームに1911譲りのシングルアクション機構を収めている。発射のたびにスライドの深い切り欠きからブロンズ色の金属がのぞく。"
            ),
            ["v_main"] = (
                "The Pit Viper is a 9x19 competition pistol from Taran Tactical Innovations. A sharply angled nose and dark finish give the pistol its unmistakable profile. Ports near the muzzle redirect gas upward to counter the rise of the barrel, helping the shooter recover the sight picture between shots.",
                "Pit Viper 是 Taran Tactical Innovations 研制的 9×19 毫米竞赛手枪。深色枪身前端以锐利的斜面收尾，形成了极易辨认的轮廓。枪口附近的开孔将部分火药燃气向上导出，抑制射击时的上跳，便于射手迅速恢复瞄准。",
                "Taran Tactical Innovationsの9×19mm競技用拳銃。暗色の銃体と鋭く斜めに切り落とされた先端が特徴的なシルエットを作る。銃口付近のポートから燃焼ガスを上方へ逃がすことで跳ね上がりを抑え、次の一発に向けて照準を戻しやすくしている。"
            ),
            ["d_main"] = (
                "The Sand Viper brings a restrained bronze finish to Taran Tactical Innovations’ 2011 line. Its broad, textured grip contrasts with the smooth flats of the slide and the sloping nose. Chambered in 9x19, this single-action pistol was designed for rapid strings of accurate fire on the competition circuit.",
                "Sand Viper 是 Taran Tactical Innovations 旗下的 2011 系列竞赛手枪，采用柔和的古铜色表面处理。宽大的握把上布满防滑纹理，与平整的套筒侧面和倾斜的前端形成鲜明对比。该枪使用 9×19 毫米弹药，单动机构适合赛场上的快速连续射击。",
                "Taran Tactical Innovationsの2011シリーズに属する競技用拳銃。落ち着いたブロンズ色の平滑なスライドと斜めに落とされた先端に対し、幅広いグリップには細かな滑り止めが刻まれている。9×19mm弾を使用し、素早い連続射撃を重視したシングルアクション式。"
            ),
            ["banshee"] = (
                "CMMG’s Banshee puts the familiar controls of an AR-pattern carbine into a compact 9x19 platform. The short overall length makes it easy to move through doorways. Mild recoil and a cyclic rate of 850 rounds per minute give the weapon a fast, even rhythm in automatic fire.",
                "CMMG Banshee 将 AR 系列熟悉的操作布局融入紧凑的 9×19 毫米卡宾枪。较短的枪身使射手在穿过门框和狭窄通道时更容易保持指向。全自动射击时后坐温和，以每分钟 850 发的射速形成轻快而均匀的节奏。",
                "AR系の操作配置を小型の9×19mmカービンに取り入れたCMMG Banshee。全長が短く、狭い通路や出入り口でも銃口を前へ向けたまま動きやすい。反動が穏やかで、フルオートでは毎分850発の軽快なリズムを刻む。"
            ),
            ["stiletto"] = (
                "A slender Italian folding knife with a spring-driven blade. Pressing the release swings the blade out from the side of the handle and locks it in line with the grip. The narrow point and long, straight profile give the stiletto its characteristic shape.",
                "一把轮廓修长的意大利式侧跳折刀。按下释放钮，刀刃便在弹簧驱动下从刀柄侧面旋出，展开后与刀柄连成一线并锁定。狭长的刀身和尖细的刀尖构成了这种折刀标志性的外形。",
                "細身のイタリア式折り畳みナイフ。ボタンを押すとばねの力で刃が柄の横から弧を描いて開き、柄と一直線になったところで固定される。まっすぐ伸びた細長い刀身と鋭い切っ先が特徴。"
            ),
        };

    private static string WeaponText(string key, string lang)
    {
        var w = WeaponNotes[key];
        return lang switch
        {
            "ch" => w.Ch,
            "jp" or "ja" => w.Jp,
            _ => w.En,
        };
    }

    private void ApplyWeaponText()
    {
        foreach (var (lang, locale) in locales.Global)
            locale.AddTransformer(data =>
            {
                foreach (var key in WeaponNotes.Keys)
                {
                    if (key == "banshee")
                        continue;
                    data![Id(key) + " Description"] = WeaponText(key, lang);
                }
                foreach (var sand in new[] { "", "sand/" })
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(
                        "team.aminus.banshee/" + sand + "lower"
                    );
                    var id = Convert.ToHexStringLower(
                        System.Security.Cryptography.SHA256.HashData(bytes).AsSpan(0, 12)
                    );
                    data![id + " Description"] = WeaponText("banshee", lang);
                }
                return data;
            });
    }
}
