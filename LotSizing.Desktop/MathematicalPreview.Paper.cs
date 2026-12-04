using System.Net;
using LotSizingDataModel.Solver.Modeling;

namespace LotSizing.Desktop;

internal static partial class MathematicalPreview
{
    internal static string Parameters(MathematicalModel model, int horizon, IEnumerable<IGrouping<string, LinearConstraint>> groups)
    {
        var direction = model.Objective.Sense.ToString() == "Maximize" ? "max" : "min";
        var families = string.Concat(groups.Select(group => $"<li>{WebUtility.HtmlEncode(Label(group.Key))} · {group.Count():N0}</li>"));
        return $"""
            <h2>{UiLanguage.Text("1. Ensembles, paramètres et variables", "1. Sets, parameters and variables")}</h2>
            <div class="paper-columns">
              <article><h3>{UiLanguage.Text("Ensembles et indices", "Sets and indices")}</h3>
                <dl>
                  <dt><i>T</i></dt><dd>{UiLanguage.Format("Périodes de planification, de 1 à {0:N0}.", "Planning periods from 1 to {0:N0}.", horizon)}</dd>
                  <dt><i>N</i>, <i>V</i>, <i>C</i></dt><dd>{UiLanguage.Text("Articles, entrepôts et centres de distribution.", "Items, warehouses and distribution centres.")}</dd>
                  <dt><i>G</i>, <i>K</i><sub>u</sub>, <i>L</i></dt><dd>{UiLanguage.Text("Gammes, postes de charge et liaisons de transport.", "Routings, work centres and transport links.")}</dd>
                  <dt><i>J</i></dt><dd>{UiLanguage.Format("Indices des {0:N0} variables du modèle développé.", "Indices of the {0:N0} variables in the expanded model.", model.VariableCount)}</dd>
                  <dt><i>K</i><sub>f</sub></dt><dd>{UiLanguage.Text("Indices des contraintes actives de la famille <i>f</i>.", "Indices of active constraints in family <i>f</i>.")}</dd>
                </dl>
              </article>
              <article><h3>{UiLanguage.Text("Paramètres métier", "Business parameters")}</h3>
                <dl>
                  <dt><i>d</i><sub>cit</sub></dt><dd>{UiLanguage.Text("Demande de l’article <i>i</i> au dépôt <i>c</i> en période <i>t</i>.", "Demand for item <i>i</i> at depot <i>c</i> in period <i>t</i>.")}</dd>
                  <dt><i>s</i><sup>ini</sup><sub>iv</sub></dt><dd>{UiLanguage.Text("Stock initial de l’article <i>i</i> à l’entrepôt <i>v</i>, lorsqu’il est fixé.", "Opening stock of item <i>i</i> at warehouse <i>v</i>, when specified.")}</dd>
                  <dt><i>L</i><sup>P</sup><sub>ukt</sub></dt><dd>{UiLanguage.Text("Capacité du poste <i>k</i> de l’usine <i>u</i> en période <i>t</i>, lorsqu’elle est plafonnée.", "Capacity of work centre <i>k</i> at plant <i>u</i> in period <i>t</i>, when capped.")}</dd>
                  <dt><i>ℓ</i><sub>g</sub>, <i>ℓ</i><sup>F</sup><sub>fiv</sub>, <i>ℓ</i><sup>Tr</sup><sub>λo</sub></dt><dd>{UiLanguage.Text("Délai applicable à un flux. Il détermine sa période d’arrivée.", "Lead time of a flow, which determines its arrival period.")}</dd>
                  <dt><i>a</i><sub>kj</sub>, <i>γ</i><sub>k</sub>, <i>b</i><sub>k</sub></dt><dd>{UiLanguage.Text("Coefficient de la variable <i>j</i>, constante à gauche et second membre calculés pour la ligne <i>k</i>.", "Coefficient of variable <i>j</i>, left-hand constant and right-hand side for row <i>k</i>.")}</dd>
                  <dt><i>c</i><sub>j</sub>, <i>c</i><sub>0</sub></dt><dd>{UiLanguage.Text("Coefficient de la variable <i>j</i> et constante de l’objectif.", "Coefficient of variable <i>j</i> and objective constant.")}</dd>
                </dl>
              </article>
            </div>
            <article><h3>{UiLanguage.Text("Variables de décision et objectif", "Decision variables and objective")}</h3>
              <p>{UiLanguage.Text("Conventions du cours, chapitre 2 : <i>x</i><sub>gt</sub> (lancement en quantité), <i>y</i><sub>gt</sub> (activation de gamme), <i>s</i><sub>ivt</sub> (stock final), <i>x</i><sup>F</sup><sub>fivt</sub> (commande), <i>x</i><sup>C</sup><sub>civt</sub> (livraison), <i>x</i><sup>Tr</sup><sub>iλot</sub> (transfert).", "Course conventions, chapter 2: <i>x</i><sub>gt</sub> (quantity launched), <i>y</i><sub>gt</sub> (routing activation), <i>s</i><sub>ivt</sub> (closing stock), <i>x</i><sup>F</sup><sub>fivt</sub> (order), <i>x</i><sup>C</sup><sub>civt</sub> (delivery), <i>x</i><sup>Tr</sup><sub>iλot</sub> (transfer).")}</p>
              <p>{UiLanguage.Text("<i>x</i><sub>j</sub> désigne une décision indexée par son identifiant dans les équations développées. Les décisions comprennent notamment les quantités produites, stockées, achetées ou expédiées et les activations.", "<i>x</i><sub>j</sub> is a decision indexed by its identifier in the expanded equations. Decisions include quantities produced, stocked, purchased or shipped, and activations.")}</p>
              <p>{UiLanguage.Format("Domaines du modèle : {0:N0} variables continues, {1:N0} entières et {2:N0} binaires. Les bornes individuelles sont dans les données OPL.", "Model domains: {0:N0} continuous, {1:N0} integer and {2:N0} binary variables. The OPL data file contains their individual bounds.", model.ContinuousVariableCount, model.IntegerVariableCount, model.BinaryVariableCount)}</p>
              <math display="block"><mrow><mi>{direction}</mi><mspace width="0.5em"/><msub><mi>c</mi><mn>0</mn></msub><mo>+</mo>
              <munder><mo>∑</mo><mrow><mi>j</mi><mo>∈</mo><mi>J</mi></mrow></munder>
              <msub><mi>c</mi><mi>j</mi></msub><msub><mi>x</mi><mi>j</mi></msub></mrow></math>
            </article>
            <article><h3>{UiLanguage.Text("Familles actives dans cette instance", "Active families in this instance")}</h3><ul class="families">{families}</ul></article>
            """;
    }

    private static string Meaning(string key) => key switch
    {
        "inventoryBalance" => UiLanguage.Text("Le stock de fin de période est égal au stock précédent augmenté des entrées et diminué des sorties. Les entrées incluent les réceptions programmées et les arrivées selon leurs délais. Le stock initial est un paramètre ou une variable selon le modèle.", "Closing stock equals previous stock plus inflows and minus outflows. Inflows include scheduled receipts and arrivals after the applicable lead times. Opening stock is a parameter or a decision variable, depending on the model."),
        "inventoryCapacity" => UiLanguage.Text("Le stock de l’article est limité par son plafond et, lorsque le modèle le permet, par la capacité supplémentaire mobilisée.", "Item stock is limited by its capacity cap and any additional capacity used when the model allows it."),
        "warehouseCapacity" => UiLanguage.Text("L’occupation de l’ensemble des articles est comparée au plafond global de l’entrepôt, avec les coefficients d’occupation du modèle.", "Total occupancy across items is compared with the overall warehouse cap using the model’s occupancy coefficients."),
        "workCenterCapacity" => UiLanguage.Text("La consommation du poste pour les opérations de la période est comparée à sa capacité disponible. Les termes actifs reflètent les options de l’instance.", "Work centre usage for the period’s operations is compared with its available capacity. The active terms reflect the instance options."),
        "demand" or "demandSatisfaction" => UiLanguage.Text("Les livraisons et les variables de service autorisées par la politique de l’instance sont reliées à la demande du dépôt.", "Deliveries and service variables allowed by the instance policy are linked to depot demand."),
        "fleet_balance" => UiLanguage.Text("Le bilan suit les véhicules présents sur un site en tenant compte des départs et des arrivées après le délai applicable.", "The balance tracks vehicles at each site, including departures and arrivals after the applicable travel time."),
        "fleet_load" => UiLanguage.Text("La quantité transportée est reliée aux véhicules affectés au chargement.", "The quantity transported is linked to vehicles allocated to loading."),
        "fleet_available" => UiLanguage.Text("Les départs sont limités par les véhicules disponibles sur le site.", "Departures are limited by the vehicles available at the site."),
        _ => ""
    };

    private static (string Formula, string? Latex, string Definitions) BusinessNotation(string family) => family switch
    {
        "inventoryBalance" => (
            "s<sub>ivt</sub> = s<sub>iv,t−1</sub> + x<sup>prev</sup><sub>ivt</sub> + P<sup>+</sup><sub>ivt</sub> + F<sup>+</sup><sub>ivt</sub> + Tr<sup>+</sup><sub>ivt</sub> − P<sup>−</sup><sub>ivt</sub> − Tr<sup>−</sup><sub>ivt</sub> − ∑<sub>c:(c,i,v)∈S</sub> x<sup>C</sup><sub>civt</sub> (2.22)",
            @"s_{ivt}=s_{iv,t-1}+x^{\mathrm{prev}}_{ivt}+P^+_{ivt}+F^+_{ivt}+\mathrm{Tr}^+_{ivt}-P^-_{ivt}-\mathrm{Tr}^-_{ivt}-\sum_{c:(c,i,v)\in S}x^C_{civt}",
            UiLanguage.Text("Socle standard du cours. P⁺ et P⁻ désignent les réceptions de production et les consommations de composants, F⁺ les réceptions fournisseurs, Tr⁺ et Tr⁻ les transferts entrants et sortants. Domaine : (i,v) ∈ I pour les stocks déclarés, t ∈ T et s<sub>ivt</sub> ≥ 0. Les extensions actives du modèle peuvent ajouter des termes au bilan.", "Standard course formulation. P⁺ and P⁻ denote production receipts and component usage, F⁺ supplier receipts, and Tr⁺ and Tr⁻ inbound and outbound transfers. Domain: (i,v) ∈ I for declared inventories, t ∈ T, and s<sub>ivt</sub> ≥ 0. Active model extensions can add terms to this balance.")),
        "demand" or "demandSatisfaction" => (
            "∑<sub>v:(c,i,v)∈S</sub> (x<sup>C</sup><sub>civt</sub> + B<sub>civt</sub> − B<sub>civ,t−1</sub> + U<sub>civt</sub>) = d<sub>cit</sub> (2.44)",
            @"\sum_{v:(c,i,v)\in S}\left(x^C_{civt}+B_{civt}-B_{civ,t-1}+U_{civt}\right)=d_{cit}",
            UiLanguage.Text("S contient les dessertes autorisées, x<sup>C</sup> désigne les livraisons, B le retard reporté et U la demande perdue. Domaine : (c,i) pour chaque série de demande déclarée et t ∈ T. Les livraisons, retards et pertes autorisés sont non négatifs. Le retard avant la période 1 vaut zéro.", "S contains eligible supply links, x<sup>C</sup> denotes deliveries, B is carried backlog and U is lost demand. Domain: (c,i) for each declared demand series and t ∈ T. Eligible delivery, backlog and shortage quantities are nonnegative. Backlog before period 1 is zero.")),
        "inventoryCapacity" => (
            "a<sup>I</sup><sub>ivt</sub> s<sub>ivt</sub> + s<sup>I</sup><sub>ivt</sub> y<sup>I</sup><sub>ivt</sub> ≤ C<sup>I</sup><sub>ivt</sub> + Ov<sup>I</sup><sub>ivt</sub> (2.25)",
            @"a^I_{ivt}s_{ivt}+s^I_{ivt}y^I_{ivt}\le C^I_{ivt}+\mathrm{Ov}^I_{ivt}",
            UiLanguage.Text("a<sup>I</sup> mesure l’occupation unitaire, s<sup>I</sup> la consommation liée à l’activation y<sup>I</sup>, C<sup>I</sup> le plafond et Ov<sup>I</sup> le supplément utilisé. Par défaut, a<sup>I</sup> vaut 1. La consommation d’activation et la capacité supplémentaire valent zéro si elles sont absentes. Le plafond s’applique uniquement sur son domaine de définition.", "a<sup>I</sup> is unit occupancy, s<sup>I</sup> activation usage, C<sup>I</sup> the cap and Ov<sup>I</sup> used additional capacity. a<sup>I</sup> defaults to 1. Activation usage and additional capacity default to zero when absent. The cap applies only on its domain of definition.")),
        "warehouseCapacity" => (
            "∑<sub>i:(i,v)∈I</sub> (a<sup>I</sup><sub>ivt</sub> s<sub>ivt</sub> + s<sup>I</sup><sub>ivt</sub> y<sup>I</sup><sub>ivt</sub>) ≤ L<sup>V</sup><sub>vt</sub> + Ov<sup>V</sup><sub>vt</sub> (2.26)",
            @"\sum_{i:(i,v)\in I}\left(a^I_{ivt}s_{ivt}+s^I_{ivt}y^I_{ivt}\right)\le L^V_{vt}+\mathrm{Ov}^V_{vt}",
            UiLanguage.Text("I contient les couples article–entrepôt. L<sup>V</sup> est le plafond global et Ov<sup>V</sup> son supplément utilisé. Par défaut, a<sup>I</sup> vaut 1. La consommation d’activation et la capacité supplémentaire valent zéro si elles sont absentes. Le plafond s’applique uniquement sur son domaine de définition.", "I contains item–warehouse pairs. L<sup>V</sup> is the overall cap and Ov<sup>V</sup> its used additional capacity. a<sup>I</sup> defaults to 1. Activation usage and additional capacity default to zero when absent. The cap applies only on its domain of definition.")),
        "fleet_load" => (
            "∑<sub>i:(i,λ,o)∈D</sub> a<sup>O</sup><sub>iot</sub> x<sup>Tr</sup><sub>iλot</sub> ≤ Q<sup>veh</sup><sub>o</sub> n<sup>dep</sup><sub>o,(charge,λ),t</sub> (2.40)",
            @"\sum_{i:(i,\lambda,o)\in D} a^O_{iot}x^{\mathrm{Tr}}_{i\lambda ot}\le Q^{\mathrm{veh}}_o n^{\mathrm{dep}}_{o,(\mathrm{charge},\lambda),t}",
            UiLanguage.Text("Q<sup>veh</sup> est la capacité d’un véhicule, n<sup>dep</sup> le nombre de véhicules qui effectuent le trajet.", "Q<sup>veh</sup> is the vehicle capacity and n<sup>dep</sup> is the number of vehicles making the trip.")),
        "fleet_balance" => (
            "n<sup>fin</sup><sub>ovt</sub> = n<sup>fin</sup><sub>ov,t−1</sub> + A<sup>veh</sup><sub>ovt</sub> − ∑<sub>p∈P⁻<sub>ov</sub></sub> n<sup>dep</sup><sub>opt</sub> (2.41)",
            @"n^{\mathrm{fin}}_{ovt}=n^{\mathrm{fin}}_{ov,t-1}+A^{\mathrm{veh}}_{ovt}-\sum_{p\in P^-_{ov}}n^{\mathrm{dep}}_{opt}",
            UiLanguage.Text("A<sup>veh</sup> compte toutes les arrivées du site, trajets chargés et à vide compris.", "A<sup>veh</sup> counts all arrivals at the site, including loaded and empty trips.")),
        "fleet_available" => (
            "∑<sub>p∈P⁻<sub>ov</sub></sub> n<sup>dep</sup><sub>opt</sub> ≤ n<sup>fin</sup><sub>ov,t−1</sub> + A<sup>dis</sup><sub>ovt</sub> (2.42)",
            @"\sum_{p\in P^-_{ov}}n^{\mathrm{dep}}_{opt}\le n^{\mathrm{fin}}_{ov,t-1}+A^{\mathrm{dis}}_{ovt}",
            UiLanguage.Text("A<sup>dis</sup> omet les arrivées de durée nulle, qui sont comptées dans le bilan de fin de période.", "A<sup>dis</sup> excludes zero-duration arrivals, which count in the closing balance.")),
        "periodicOperatingExpenditureBudget" => (
            "∑<sub>j∈J⁺<sub>t</sub></sub> c<sub>j</sub> x<sub>j</sub> ≤ B<sup>dep</sup><sub>t</sub> (2.58)",
            @"\sum_{j\in J^+_t}c_jx_j\le B^{\mathrm{dep}}_t",
            UiLanguage.Text("J⁺<sub>t</sub> regroupe les termes de dépense imputés à la période t.", "J⁺<sub>t</sub> includes expenditure terms assigned to period t.")),
        "cashBalance" => (
            "κ<sub>t</sub> = κ<sub>t−1</sub> + φ<sub>t</sub> + ∑<sub>j∈Jmon : cⱼ&lt;0, π(j)+δ⁺=t</sub> (−c<sub>j</sub>) x<sub>j</sub> − ∑<sub>j∈Jmon : cⱼ&gt;0, π(j)+δ⁻=t</sub> c<sub>j</sub> x<sub>j</sub> (2.59)",
            @"\kappa_t=\kappa_{t-1}+\phi_t+\sum_{j\in J_{\mathrm{mon}}:\,c_j<0,\,\pi(j)+\delta^+=t}(-c_j)x_j-\sum_{j\in J_{\mathrm{mon}}:\,c_j>0,\,\pi(j)+\delta^-=t}c_jx_j",
            UiLanguage.Text("κ est le solde de trésorerie et φ le flux net fixe. δ⁺ et δ⁻ décalent les encaissements et décaissements.", "κ is the cash balance and φ is the fixed net cash flow. δ⁺ and δ⁻ shift receipts and payments.")),
        "workCenterCapacity" => (
            "∑<sub>g∈G<sub>uk</sub></sub> (a<sup>P</sup><sub>uk,i(g),t</sub> x<sub>gt</sub> + b̂<sup>P</sup><sub>uk,i(g),t</sub> y<sub>gt</sub>) + ∑<sub>f∈B<sub>uk</sub></sub> b<sup>Fam</sup><sub>ft</sub> y<sup>F</sup><sub>ft</sub> ≤ L<sup>P</sup><sub>ukt</sub> + Ov<sup>P</sup><sub>ukt</sub> (2.10)",
            @"\sum_{g\in G_{uk}}\left(a^P_{uk,i(g),t}x_{gt}+\widehat b^P_{uk,i(g),t}y_{gt}\right)+\sum_{f\in B_{uk}}b^{\mathrm{Fam}}_{ft}y^F_{ft}\le L^P_{ukt}+\mathrm{Ov}^P_{ukt}\quad \forall (u,k,t)\in\operatorname{dom}(L^P)",
            UiLanguage.Text("Pour (u,k,t) ∈ dom(L<sup>P</sup>), G<sub>uk</sub> regroupe les gammes utilisant ce poste et B<sub>uk</sub> ses familles de réglage. i(g) est l’article de la gamme. a<sup>P</sup> vaut 1 par défaut. b̂<sup>P</sup> et b<sup>Fam</sup> sont les temps de réglage, individuels et par famille.", "For (u,k,t) ∈ dom(L<sup>P</sup>), G<sub>uk</sub> contains the routings using the work centre and B<sub>uk</sub> its setup families. i(g) is the routing’s item. a<sup>P</sup> defaults to 1. b̂<sup>P</sup> and b<sup>Fam</sup> are individual and family setup times.")),
        "supplierCapacity" => (
            "0 ≤ x<sup>F</sup><sub>fivt</sub> ≤ x̄<sup>F</sup><sub>fivt</sub>",
            @"0\le x^F_{fivt}\le\bar{x}^F_{fivt}\quad\forall(f,i,v,t)\in\operatorname{dom}(\bar{x}^F)",
            UiLanguage.Text("x̄<sup>F</sup> plafonne la quantité commandée pour chaque (f,i,v,t) ∈ dom(x̄<sup>F</sup>), c’est-à-dire les livraisons fournisseur et périodes où le plafond est défini.", "x̄<sup>F</sup> caps the quantity ordered for each (f,i,v,t) ∈ dom(x̄<sup>F</sup>), the supplier delivery and period tuples with a defined cap.")),
        "transportResourceCapacity" => (
            "∑<sub>(i,λ,o)∈D</sub> (a<sup>O</sup><sub>iot</sub> x<sup>Tr</sup><sub>iλot</sub> + b<sup>O</sup><sub>iot</sub> y<sup>Tr</sup><sub>iλot</sub>) ≤ L<sup>O</sup><sub>ot</sub> + Ov<sup>O</sup><sub>ot</sub> (2.32)",
            @"\sum_{(i,\lambda,o)\in D}\left(a^O_{iot}x^{\mathrm{Tr}}_{i\lambda ot}+b^O_{iot}y^{\mathrm{Tr}}_{i\lambda ot}\right)\le L^O_{ot}+\mathrm{Ov}^O_{ot}\quad\forall(o,t)\in\operatorname{dom}(L^O)",
            UiLanguage.Text("D regroupe les triplets article–liaison–moyen admissibles. La contrainte s’applique à (o,t) ∈ dom(L<sup>O</sup>). La borne 0 ≤ Ov<sup>O</sup><sub>ot</sub> ≤ O̅v̅<sup>O</sup><sub>ot</sub> (2.33) est portée par le domaine de cette variable dans le solveur.", "D contains eligible item–lane–resource triples. This constraint applies to (o,t) ∈ dom(L<sup>O</sup>). The bound 0 ≤ Ov<sup>O</sup><sub>ot</sub> ≤ O̅v̅<sup>O</sup><sub>ot</sub> (2.33) is carried by that variable’s domain in the solver.")),
        "transportSpecificCapacity" => (
            "∑<sub>λ:(i,λ,o)∈D</sub> (a<sup>O</sup><sub>iot</sub> x<sup>Tr</sup><sub>iλot</sub> + b<sup>O</sup><sub>iot</sub> y<sup>Tr</sup><sub>iλot</sub>) ≤ L<sup>OI</sup><sub>iot</sub> + ∑<sub>λ:(i,λ,o)∈D</sub> Ov<sup>OI</sup><sub>iλot</sub> (2.34)",
            @"\sum_{\lambda:(i,\lambda,o)\in D}\left(a^O_{iot}x^{\mathrm{Tr}}_{i\lambda ot}+b^O_{iot}y^{\mathrm{Tr}}_{i\lambda ot}\right)\le L^{OI}_{iot}+\sum_{\lambda:(i,\lambda,o)\in D}\mathrm{Ov}^{OI}_{i\lambda ot}\quad\forall(i,o,t)\in\operatorname{dom}(L^{OI})",
            UiLanguage.Text("Pour (i,o,t) ∈ dom(L<sup>OI</sup>), L<sup>OI</sup> borne la charge de l’article i sur les liaisons du moyen o. Les transferts x<sup>Tr</sup> sont définis sur dom(X<sup>Tr</sup>), c’est-à-dire les triplets admissibles dans D et les périodes utilisables.", "For (i,o,t) ∈ dom(L<sup>OI</sup>), L<sup>OI</sup> limits the load of item i across lanes for resource o. Transfers x<sup>Tr</sup> are defined on dom(X<sup>Tr</sup>), the eligible triples in D and applicable periods.")),
        "transportAdditionalCapacityBudget" => (
            "∑<sub>λ:(i,λ,o)∈D</sub> Ov<sup>OI</sup><sub>iλot</sub> ≤ O̅v̅<sup>OI</sup><sub>iot</sub> (2.35)",
            @"\sum_{\lambda:(i,\lambda,o)\in D}\mathrm{Ov}^{OI}_{i\lambda ot}\le \overline{\mathrm{Ov}}^{OI}_{iot}\quad\forall(i,o,t)\in\operatorname{dom}(L^{OI})",
            UiLanguage.Text("Pour (i,o,t) ∈ dom(L<sup>OI</sup>), O̅v̅<sup>OI</sup> borne le supplément total alloué aux liaisons si ce budget est défini.", "For (i,o,t) ∈ dom(L<sup>OI</sup>), O̅v̅<sup>OI</sup> caps total additional capacity allocated to lanes when this budget is defined.")),
        "productionSetupLink" => (
            "x<sub>gt</sub> ≤ M<sub>gt</sub> y<sub>gt</sub>",
            @"x_{gt}\le M_{gt}y_{gt}",
            UiLanguage.Text("Une quantité positive x<sub>gt</sub> nécessite l’activation binaire y<sub>gt</sub>. M<sub>gt</sub> est la borne estimée par le modèle pour cette gamme et cette période.", "Positive quantity x<sub>gt</sub> requires binary activation y<sub>gt</sub>. M<sub>gt</sub> is the model’s estimated bound for this routing and period.")),
        "productionFamilySetupLink" => (
            "y<sub>gt</sub> ≤ y<sup>F</sup><sub>ft</sub>,  g ∈ G<sub>f</sub>",
            @"y_{gt}\le y^F_{ft},\qquad g\in G_f",
            UiLanguage.Text("G<sub>f</sub> regroupe les gammes des articles de la famille f qui utilisent son poste. Leur activation y exige le réglage de la famille y<sup>F</sup>.", "G<sub>f</sub> contains member-item routings using the family’s work centre. Routing activation y requires family setup y<sup>F</sup>.")),
        "workCenterActivationLink" => (
            "∑<sub>g∈G<sub>ukt</sub><sup>+</sup></sub> a<sup>P</sup><sub>uk,i(g),t</sub> x<sub>gt</sub> ≤ L<sup>P</sup><sub>ukt</sub> z<sup>P</sup><sub>ukt</sub>",
            @"\sum_{g\in G^+_{ukt}}a^P_{uk,i(g),t}x_{gt}\le L^P_{ukt}z^P_{ukt}",
            UiLanguage.Text("G<sup>+</sup><sub>ukt</sub> contient les gammes dont la consommation unitaire est positive. Sur ce poste plafonné, leur charge positive exige l’activation z<sup>P</sup>.", "G<sup>+</sup><sub>ukt</sub> contains routings with positive unit usage. Their positive load requires activation z<sup>P</sup> at this capped work centre.")),
        "workCenterActivationQuantity" => (
            "x<sub>gt</sub> ≤ M<sub>gt</sub> z<sup>P</sup><sub>ukt</sub>",
            @"x_{gt}\le M_{gt}z^P_{ukt}",
            UiLanguage.Text("Cette contrainte impose l’activation du poste même lorsque sa capacité n’est pas plafonnée ou que la consommation unitaire de la gamme n’est pas positive.", "This constraint requires work-centre activation even when capacity is uncapped or the routing’s unit usage is not positive.")),
        _ => ("", null, "")
    };

    internal static string? CompactLatex(string family) => BusinessNotation(family).Latex;

    internal static string FamilyIntroduction(IGrouping<string, LinearConstraint> family)
    {
        var title = WebUtility.HtmlEncode(Label(family.Key));
        var meaning = WebUtility.HtmlEncode(Meaning(family.Key));
        var (formula, latex, definitions) = BusinessNotation(family.Key);
        var business = formula.Length == 0
            ? $"<p>{UiLanguage.Text("Aucune notation compacte n’est définie pour cette famille.", "No compact notation is defined for this family.")}</p>"
            : $"<p class='business-formula' data-latex=\"{WebUtility.HtmlEncode(latex)}\">{formula}</p><p>{definitions}</p>";

        return $"""
            <h2>2. {UiLanguage.Text("Contraintes", "Constraints")} · {title}</h2>
            <article>
              {(meaning.Length == 0 ? "" : $"<p>{meaning}</p>")}
              {business}
            </article>
            """;
    }
}
