namespace Dugout.Data
{
    /// <summary>
    /// Name pools for procedural world generation, grouped by naming region rather than by nation
    /// so that neighbouring countries can share a plausible pool.
    ///
    /// Names are authored as space-separated strings and split once at startup. That keeps the
    /// source compact and, more importantly, produces one string array per pool instead of the
    /// thousands of separate string literals a per-entry array initialiser would emit into the
    /// assembly's metadata.
    /// </summary>
    public static class NameData
    {
        public const int RegionBritish = 0;
        public const int RegionIberian = 1;
        public const int RegionItalian = 2;
        public const int RegionGermanic = 3;
        public const int RegionFrench = 4;
        public const int RegionNordic = 5;
        public const int RegionSlavic = 6;
        public const int RegionBalkan = 7;
        public const int RegionAnatolian = 8;
        public const int RegionMaghreb = 9;
        public const int RegionWestAfrican = 10;
        public const int RegionEastAfrican = 11;
        public const int RegionLatin = 12;
        public const int RegionEastAsian = 13;
        public const int RegionDutch = 14;
        public const int RegionAnglo = 15;

        public const int RegionCount = 16;

        public static readonly string[] RegionNames =
        {
            "British", "Iberian", "Italian", "Germanic", "French", "Nordic", "Slavic", "Balkan",
            "Anatolian", "Maghreb", "West African", "East African", "Latin American", "East Asian",
            "Dutch", "Anglosphere"
        };

        private static readonly string[] FirstNameSource =
        {
            // British
            "James John Robert Michael William David Thomas Daniel Harry Jack Charlie George Oliver Jacob Alfie Joshua Callum Ryan Liam Connor Ethan Lewis Kyle Aaron Adam Reece Jordan Nathan Luke Owen Dean Craig Scott Gary Wayne Paul Andrew Stephen Marcus Declan",
            // Iberian
            "Sergio Javier Carlos Diego Miguel Alvaro Pablo Rafael Fernando Andres Jorge Ruben Ivan Adrian Marcos Hugo Bruno Tiago Rui Nuno Joao Pedro Ricardo Vitor Gonzalo Alberto Cesar Raul Borja Isco Aitor Unai Mikel Xabi Ander Iker Asier Jon Gorka Julen",
            // Italian
            "Marco Andrea Luca Matteo Alessandro Francesco Lorenzo Davide Simone Federico Giovanni Antonio Stefano Roberto Fabio Riccardo Giuseppe Nicola Emanuele Daniele Gianluca Salvatore Cristian Michele Pietro Vincenzo Tommaso Filippo Leonardo Alessio Manuel Samuele Mattia Gabriele Edoardo Domenico Raffaele Enrico Claudio Massimo",
            // Germanic
            "Lukas Jonas Felix Maximilian Leon Paul Elias Noah Julian Tim Niklas Florian Sebastian Tobias Fabian Marcel Dominik Christoph Andreas Stefan Matthias Benedikt Moritz Philipp Simon Jannik Nico Kevin Patrick Marvin Erik Hendrik Bastian Thorsten Rainer Dieter Klaus Uwe Jurgen Manuel",
            // French
            "Antoine Lucas Hugo Nathan Enzo Theo Mathis Clement Maxime Alexandre Julien Romain Quentin Florian Guillaume Baptiste Corentin Valentin Thibault Adrien Kylian Ousmane Moussa Ibrahim Youssouf Amine Karim Mehdi Rayan Jules Louis Arthur Gabriel Raphael Etienne Olivier Pascal Laurent Cedric Yann",
            // Nordic
            "Erik Lars Anders Johan Magnus Henrik Fredrik Oskar Emil Viktor Elias Mattias Jonas Nils Axel Kasper Mikkel Rasmus Frederik Anton Sebastian Marius Sander Jonas Kristian Aleksander Bjorn Sigurd Halvard Torbjorn Ville Aleksi Joonas Mikael Teemu Niko Juho Lauri Eetu Onni",
            // Slavic
            "Ivan Dmitri Sergei Aleksei Andrei Nikolai Pavel Mikhail Viktor Oleg Roman Denis Artem Maksim Vladislav Yaroslav Bohdan Taras Piotr Tomasz Marcin Michal Kamil Jakub Bartosz Mateusz Rafal Grzegorz Lukasz Dawid Jaroslav Vaclav Ondrej Petr Martin Radek Filip Milan Zdenek Vojtech",
            // Balkan
            "Nikola Marko Stefan Luka Milos Aleksandar Dusan Filip Vladimir Nemanja Branko Zoran Dragan Goran Ivica Ante Josip Mario Domagoj Mateo Andrej Blaz Rok Jan Matic Bojan Darko Slobodan Zeljko Vedran Emir Haris Adnan Amir Denis Elvis Semir Miralem Edin Asmir",
            // Anatolian
            "Mehmet Mustafa Ahmet Emre Burak Cenk Hakan Arda Kerem Yusuf Ozan Serdar Volkan Umut Kaan Berkay Onur Tolga Ilkay Selcuk Gokhan Caner Ferhat Enes Halil Okan Baris Deniz Sinan Erhan Giorgos Dimitris Kostas Nikos Panagiotis Vasilis Christos Andreas Stelios Petros",
            // Maghreb
            "Youssef Amine Mohamed Ayoub Hamza Anas Ilyas Bilal Reda Zakaria Achraf Nabil Karim Sofiane Mehdi Yassine Walid Adel Riyad Islam Aymen Faouzi Nordine Rachid Samir Tarek Farid Kamel Hicham Jamal Omar Khalid Salah Marwan Ziyad Nasser Tahar Rami Sami Chakib",
            // West African
            "Kwame Kofi Yaw Kwesi Emmanuel Michael Samuel Daniel Isaac Joseph Abdoulaye Mamadou Ousmane Cheikh Ibrahima Alassane Moussa Boubacar Sadio Idrissa Chukwu Chinedu Emeka Obinna Ifeanyi Kelechi Victor Ahmed Sekou Lamine Baba Issa Souleymane Amadou Modou Pape Serge Didier Yaya Salomon",
            // East African
            "Tesfaye Abebe Bekele Getachew Haile Solomon Yohannes Dawit Kaleb Mesfin Juma Baraka Rashid Hassan Salim Omari Athumani Musa Ali Faraji Wanjala Otieno Onyango Kamau Mwangi Njoroge Kipchoge Kiprop Ochieng Odhiambo Tendai Farai Tapiwa Simba Blessing Takudzwa Sipho Thabo Bongani Lwazi",
            // Latin American
            "Juan Luis Carlos Jose Miguel Diego Santiago Matias Nicolas Facundo Agustin Franco Lautaro Emiliano Thiago Gonzalo Rodrigo Sebastian Alejandro Cristian Gabriel Rafael Bruno Vinicius Lucas Gustavo Douglas Everton Ronaldo Alisson Marcelo Renato Fabricio Wilson Jefferson Anderson Elias Cristobal Ignacio Benjamin",
            // East Asian
            "Hiroshi Takumi Yuto Shota Kenta Daiki Ryota Sota Haruto Kaito Minjun Seojun Doyoon Jihoon Hyunwoo Junseo Sungmin Taeyang Woojin Jaehyun Wei Hao Jun Lei Feng Cheng Yang Bo Kai Ming Nguyen Tuan Minh Duc Hung Thanh Somchai Anucha Chaiwat Kiattisak",
            // Dutch
            "Daan Sem Lucas Milan Levi Luuk Bram Thijs Sven Ruben Jesse Stijn Tim Niels Bas Joost Rick Koen Teun Mees Wesley Dirk Hendrik Willem Pieter Jeroen Maarten Sander Vincent Frank Kevin Justin Nathan Nigel Quincy Romeo Xavi Donny Steven Memphis",
            // Anglosphere
            "Tyler Brandon Austin Cody Dylan Trevor Chase Blake Hunter Colton Landon Mason Grayson Weston Jaxon Kaden Zane Brody Ashton Camden Jayden Caleb Preston Riley Beau Angus Lachlan Darcy Hamish Fletcher Bailey Cooper Jarrah Kai Tane Manaia Rewi Wiremu Sione Filipe"
        };

        private static readonly string[] LastNameSource =
        {
            // British
            "Smith Jones Taylor Brown Williams Wilson Johnson Davies Robinson Wright Thompson Evans Walker White Roberts Green Hall Wood Jackson Clarke Turner Hill Cooper Ward Morris Baker Cook Bailey Bennett Carter Phillips Watson Murray Kelly Doyle Fletcher Hughes Reid Shaw Marshall Stewart Cameron Fraser Grant Docherty Sutherland Buchanan Whitaker Preston Ashworth",
            // Iberian
            "Garcia Martinez Lopez Sanchez Perez Gonzalez Rodriguez Fernandez Ruiz Diaz Moreno Alvarez Romero Navarro Torres Dominguez Vazquez Ramos Gil Serrano Blanco Molina Castro Ortega Delgado Marin Rubio Sanz Iglesias Medina Cortes Santos Silva Ferreira Pereira Oliveira Costa Rodrigues Almeida Carvalho Teixeira Lourenco Barbosa Cardoso Antunes Figueiredo Machado Mendes Nogueira Ribeiro",
            // Italian
            "Rossi Russo Ferrari Esposito Bianchi Romano Colombo Ricci Marino Greco Bruno Gallo Conti Costa Giordano Mancini Rizzo Lombardi Moretti Barbieri Fontana Santoro Mariani Rinaldi Caruso Ferrara Galli Martini Leone Longo Gentile Martinelli Vitale Lombardo Serra Coppola Sanna Pellegrini Palumbo Farina Testa Grasso Villa Monti Battaglia Pagano Basile Sorrentino Amato Silvestri",
            // Germanic
            "Muller Schmidt Schneider Fischer Weber Meyer Wagner Becker Schulz Hoffmann Schafer Koch Bauer Richter Klein Wolf Schroder Neumann Schwarz Zimmermann Braun Kruger Hofmann Hartmann Lange Werner Krause Meier Lehmann Schmitt Gruber Huber Winkler Moser Berger Steiner Fuchs Brandl Ebner Wimmer Auer Hofer Reiter Egger Lang Baumgartner Pichler Haas Aigner Wallner",
            // French
            "Martin Bernard Dubois Thomas Robert Richard Petit Durand Leroy Moreau Simon Laurent Lefebvre Michel Garcia David Bertrand Roux Vincent Fournier Morel Girard Andre Mercier Dupont Lambert Bonnet Francois Martinez Legrand Garnier Faure Rousseau Blanc Guerin Muller Henry Roussel Nicolas Perrin Morin Mathieu Clement Gauthier Dumont Lopez Fontaine Chevalier Robin Masson",
            // Nordic
            "Andersson Johansson Karlsson Nilsson Eriksson Larsson Olsson Persson Svensson Gustafsson Pettersson Jonsson Jansson Hansson Bengtsson Lindberg Lindgren Berg Bergstrom Lundberg Hansen Nielsen Jensen Pedersen Andersen Christensen Larsen Sorensen Rasmussen Jorgensen Madsen Kristiansen Olsen Johansen Haaland Berge Solberg Virtanen Korhonen Makinen Nieminen Heikkinen Laine Salminen Hamalainen Koskinen Jarvinen Lehtonen Saarinen Toivonen",
            // Slavic
            "Ivanov Smirnov Kuznetsov Popov Volkov Sokolov Lebedev Novikov Morozov Petrov Egorov Pavlov Kozlov Stepanov Nikolaev Orlov Andreev Makarov Nikitin Zakharov Shevchenko Kovalenko Bondarenko Tkachenko Kravchenko Oliynyk Melnyk Nowak Kowalski Wisniewski Wojcik Kowalczyk Kaminski Lewandowski Zielinski Szymanski Dabrowski Kozlowski Jankowski Mazur Novak Svoboda Novotny Dvorak Cerny Prochazka Kucera Vesely Horak Nemec",
            // Balkan
            "Jovanovic Petrovic Nikolic Markovic Djordjevic Stojanovic Ilic Pavlovic Milosevic Stankovic Popovic Kovacevic Lukic Vukovic Ristic Todorovic Horvat Kovacic Modric Rakitic Perisic Brozovic Vrsaljko Lovren Mandzukic Kramaric Novakovic Zupan Kranjc Potocnik Hadzic Begovic Dzeko Salihovic Mujic Halilovic Osmanovic Ramic Alispahic Sarajlic Georgiev Dimitrov Ivanov Petrov Stoichkov Berbatov Hristov Angelov Kolev Todorov",
            // Anatolian
            "Yilmaz Kaya Demir Sahin Celik Yildiz Yildirim Ozturk Aydin Ozdemir Arslan Dogan Kilic Aslan Cetin Kara Koc Kurt Ozkan Simsek Polat Erdogan Korkmaz Ozer Aksoy Turan Tekin Yalcin Bulut Guler Papadopoulos Georgiou Nikolaou Vasiliou Ioannou Christou Dimitriou Konstantinou Antoniou Panagiotou Karagiannis Oikonomou Makris Stavrou Petrou Alexiou Angelopoulos Katsaros Samaras Fotiadis",
            // Maghreb
            "Benali Bouzid Cherif Haddad Khelifi Mansouri Meziane Ouali Rahmani Saidi Taleb Zeroual Amrani Belkacem Boumediene Chaabane Djelloul Ferhaoui Ghezali Hamdi Alaoui Benjelloun Chraibi Fassi Idrissi Lahlou Sekkat Tazi Bennani Berrada Hakimi Ziyech Amrabat Boufal Mazraoui Ounahi Regragui Saiss Masina Harit Msakni Khazri Sassi Skhiri Laidouni Talbi Bronn Abdi Chaouat Jaziri",
            // West African
            "Mensah Boateng Owusu Asante Adjei Appiah Osei Agyeman Nkrumah Amoah Diallo Traore Keita Toure Cisse Sylla Camara Bah Sow Balde Okonkwo Okafor Eze Nwachukwu Adeyemi Adebayo Olawale Chukwuemeka Obi Nnamdi Diop Ndiaye Faye Gueye Sarr Seck Thiaw Mbaye Dieng Niang Kone Coulibaly Diarra Sanogo Ouattara Bamba Yeboah Tetteh Quartey Lamptey",
            // East African
            "Tesfaye Gebremariam Haile Bekele Mekonnen Assefa Girma Wolde Desta Alemu Juma Mwinyi Hamisi Rashidi Salum Bakari Mohammed Msuya Kimaro Mrema Otieno Ochieng Odhiambo Onyango Owino Ouma Wanyama Wekesa Barasa Simiyu Kamau Mwangi Njoroge Karanja Gitau Waweru Muriuki Wachira Kariuki Maina Moyo Ncube Dube Sibanda Chikafu Mutasa Marufu Chikwature Zvobgo Mhlanga",
            // Latin American
            "Gonzalez Rodriguez Fernandez Lopez Martinez Perez Gomez Sanchez Romero Diaz Alvarez Torres Ruiz Ramirez Flores Acosta Benitez Medina Herrera Aguirre Silva Santos Oliveira Souza Pereira Lima Carvalho Ribeiro Almeida Barbosa Rocha Dias Nascimento Moreira Cardoso Teixeira Correia Araujo Cavalcante Monteiro Vargas Castillo Rojas Munoz Espinoza Contreras Fuentes Reyes Guzman Sandoval",
            // East Asian
            "Tanaka Suzuki Sato Watanabe Takahashi Ito Yamamoto Nakamura Kobayashi Kato Yoshida Yamada Sasaki Matsumoto Inoue Kimura Hayashi Shimizu Yamaguchi Saito Kim Lee Park Choi Jung Kang Cho Yoon Jang Lim Wang Zhang Liu Chen Yang Huang Zhao Wu Zhou Xu Nguyen Tran Pham Hoang Phan Vu Dang Bui Do Ngo",
            // Dutch
            "DeJong VanDijk Bakker Visser Smit Meijer DeBoer Mulder DeGroot Bos Vos Peters Hendriks VanLeeuwen Dekker Brouwer DeWit Dijkstra Smits DeGraaf VanDerBerg Kuiper Post Verhoeven Koster Prins Blom Huisman Timmermans Willems Maes Peeters Janssens Mertens Claes Goossens Wouters DeSmet Vermeulen Declercq VanDamme Lemmens Verstraeten Cools Michiels Segers Hermans Coppens Aerts Stevens",
            // Anglosphere
            "Miller Anderson Thomas Jackson Harris Martin Thompson Garcia Robinson Clark Lewis Walker Young Allen King Scott Green Adams Baker Nelson Hill Campbell Mitchell Roberts Carter Phillips Evans Turner Parker Collins Edwards Stewart Morris Murphy Cook Rogers Morgan Peterson Cooper Reed Bailey Bell Kelly Howard Ward Cox Richardson Wood Watson Brooks"
        };

        private static readonly string[] CitySource =
        {
            // British
            "Ashford Bramley Cranfield Danesford Eastvale Fenwick Glenmoor Harlow Ironbridge Kestrel Langdon Marbury Northgate Oakhaven Pennhill Quarrow Redbourne Stanwick Thornbury Upminster Valeford Westmere Yarrowby Blackmoor Cravenshire Dunmore Elsworth Fairhaven Greystone Hollybrook",
            // Iberian
            "Alcala Badajoz Calahorra Duenas Estella Figueres Granadilla Huesca Iznajar Jumilla Lorca Manresa Navalmoral Olivenza Palencia Quintanar Requena Sagunto Talavera Utrera Vilanova Zafra Aveiro Braganca Chaves Evora Faro Guimaraes Leiria Portimao",
            // Italian
            "Arezzo Bergamo Cesena Domodossola Empoli Faenza Grosseto Imola Lecco Mantova Novara Orvieto Pescara Rimini Savona Terni Udine Varese Vicenza Asti Brindisi Caserta Foggia Lucca Matera Pisa Ravenna Siena Trapani Treviso",
            // Germanic
            "Aalen Bamberg Coburg Detmold Eisenach Fulda Gotha Herford Ingolstadt Jena Kempten Landshut Meppen Neuss Offenburg Passau Ravensburg Siegen Trier Ulm Verden Weiden Zwickau Bregenz Dornbirn Feldkirch Klagenfurt Leoben Steyr Villach",
            // French
            "Angers Bayonne Cholet Dax Epinal Frejus Gap Hyeres Issoire Joue Laval Melun Nevers Orange Poitiers Quimper Roanne Sete Tarbes Vannes Albi Beziers Chartres Douai Evreux Guingamp Lorient Macon Niort Rodez",
            // Nordic
            "Aalborg Boras Charlottenlund Drammen Esbjerg Falun Gjovik Halmstad Ikast Jonkoping Karlstad Lillestrom Molde Norrkoping Odense Piteå Randers Skien Trollhattan Umea Vaxjo Ystad Aarhus Bodo Espoo Hameenlinna Joensuu Kotka Lahti Mikkeli",
            // Slavic
            "Astrakhan Bryansk Cheboksary Dubna Elets Gomel Irkutsk Kaluga Lipetsk Murom Novgorod Orel Pskov Ryazan Smolensk Tambov Ulyanovsk Vologda Yaroslavl Zhytomyr Bialystok Czestochowa Gdynia Kielce Legnica Olsztyn Radom Rzeszow Torun Zabrze",
            // Balkan
            "Aleksinac Banja Cacak Doboj Foca Gorazde Herceg Ilidza Jajce Kraljevo Leskovac Mostar Nis Odzaci Pancevo Ruma Sabac Tuzla Uzice Valjevo Zrenjanin Bitola Ohrid Prilep Shkoder Vlore Arad Bacau Craiova Galati",
            // Anatolian
            "Adapazari Balikesir Corum Denizli Edirne Giresun Isparta Karaman Malatya Nevsehir Ordu Rize Samsun Tokat Usak Van Yozgat Zonguldak Aydin Bolu Chania Drama Ioannina Kavala Larisa Patra Rhodes Serres Volos Xanthi",
            // Maghreb
            "Agadir Batna Constantine Djelfa Essaouira Fes Ghardaia Kenitra Larache Meknes Nador Oujda Ouargla Setif Sidi Tanger Tetouan Tiaret Tlemcen Zagora Bizerte Gabes Kairouan Monastir Nabeul Sfax Sousse Tozeur Zarzis Mahdia",
            // West African
            "Abeokuta Bauchi Calabar Enugu Ibadan Jos Kaduna Lokoja Makurdi Onitsha Owerri Sokoto Warri Yola Zaria Kumasi Takoradi Tamale Cape Tema Thies Kaolack Ziguinchor Bamako Sikasso Bobo Korhogo Daloa Bouake Sanniquellie",
            // East African
            "Arusha Bahir Dessie Dodoma Eldoret Gondar Hawassa Iringa Jinja Kisumu Lira Mbeya Mombasa Nakuru Nyeri Mwanza Soroti Tanga Thika Zanzibar Bulawayo Gweru Kwekwe Masvingo Mutare Chinhoyi Lusaka Ndola Kitwe Livingstone",
            // Latin American
            "Avellaneda Bahia Cordoba Junin Lanus Mendoza Neuquen Parana Quilmes Rosario Salta Tandil Tucuman Zarate Campinas Curitiba Fortaleza Goiania Londrina Maceio Natal Niteroi Recife Santos Uberlandia Antofagasta Concepcion Iquique Rancagua Valdivia",
            // East Asian
            "Akita Chiba Fukui Gifu Hamamatsu Iwaki Kanazawa Kumamoto Matsuyama Nagano Okayama Sakai Toyama Utsunomiya Wakayama Ansan Bucheon Changwon Daejeon Gimhae Jeonju Pohang Suwon Ulsan Yongin Changsha Foshan Hefei Jinan Kunming",
            // Dutch
            "Alkmaar Breda Deventer Eindhoven Groningen Haarlem Leiden Maastricht Nijmegen Roosendaal Sittard Tilburg Utrecht Venlo Zwolle Almelo Apeldoorn Delft Enschede Helmond Aalst Brugge Genk Hasselt Kortrijk Leuven Mechelen Oostende Roeselare Waregem",
            // Anglosphere
            "Ashfield Brookvale Cedarton Dunmore Elmhurst Fairview Glenbrook Hartley Ironwood Junction Kingsway Lakeside Millbrook Newhaven Oakridge Parkside Ridgeway Stonebridge Thornhill Vermont Westbrook Yarraville Ballarat Bendigo Geelong Toowoomba Rotorua Tauranga Napier Invercargill"
        };

        /// <summary>Club name decorations. Index 0 is a prefix bank, index 1 a suffix bank.</summary>
        private static readonly string[] ClubPrefixSource =
        {
            "AFC FC Royal Sporting Athletic",                    // British
            "Real Deportivo Atletico Sporting Unione",           // Iberian
            "AC US Calcio Unione Virtus",                        // Italian
            "FC SV TSV VfB SC",                                  // Germanic
            "AS FC Olympique Stade Racing",                      // French
            "IF IK BK FK Idrott",                                // Nordic
            "FK Dynamo Lokomotiv Zenit Spartak",                 // Slavic
            "FK NK HNK Rad Buducnost",                           // Balkan
            "Spor Genclik AS PAE Enosis",                        // Anatolian
            "AS CS US Ittihad Wydad",                            // Maghreb
            "FC Hearts Kotoko Enyimba Rangers",                  // West African
            "FC Simba Yanga Gor Blues",                          // East African
            "CA CD Club Deportivo Atletico",                     // Latin American
            "FC Reysol Antlers Sanfrecce Frontale",              // East Asian
            "FC SC VV RKC Sparta",                               // Dutch
            "FC City Sporting United Athletic"                   // Anglosphere
        };

        private static readonly string[] ClubSuffixSource =
        {
            "United City Rovers Town Wanderers Albion County Athletic Forest Vale",
            "CF Unido Balompie Sporting FC Deportivo Olimpico Recreativo Union Atletico",
            "Calcio FC Nuova Pro Virtus Sportiva Unione Nova Ideale Reale",
            "04 09 1900 Union Kickers SV FC Sport Verein Eintracht",
            "FC Sportif Olympique Racing Union Athletique Club Etoile Stade Cercle",
            "IF BK FF IK United Fotboll Sport AIK Boldklub Idrottsforening",
            "Dynamo Torpedo Metalist Arsenal Zorya Karpaty Volyn Shakhtar Chornomorets Krylia",
            "Zvezda Partizan Sloboda Radnicki Napredak Jedinstvo Mladost Sloga Borac Proleter",
            "Spor Belediyespor Gucu Idman Yurdu Aris Panionios Ethnikos Doxa Iraklis",
            "Sportif Chabab Olympique Raja Nasr Ahly Ittihad Wydad Difaa Union",
            "United Stars Kotoko Hearts Rangers Pillars Warriors Rovers Lions Eagles",
            "SC United Stars Sofapaka Leopards City Warriors Rangers Highlanders Pirates Lions",
            "Junior Unidos Nacional Atletico Deportivo Sportivo Racing Central Universidad Independiente",
            "SC FC United Elite Dragons Tigers Bulls Blaze Wave Storm",
            "Boys FC Eendracht Sport Vooruit Vitesse Willem Excelsior Roda Fortuna",
            "City United FC Rovers Wanderers Athletic Strikers Phoenix Rangers Knights"
        };

        private static readonly string[][] _first = Split(FirstNameSource);
        private static readonly string[][] _last = Split(LastNameSource);
        private static readonly string[][] _city = Split(CitySource);
        private static readonly string[][] _clubPrefix = Split(ClubPrefixSource);
        private static readonly string[][] _clubSuffix = Split(ClubSuffixSource);

        private static string[][] Split(string[] source)
        {
            string[][] result = new string[source.Length][];
            for (int i = 0; i < source.Length; i++)
            {
                result[i] = source[i].Split(' ');
            }
            return result;
        }

        public static string[] FirstNames(int region) { return _first[region % RegionCount]; }
        public static string[] LastNames(int region) { return _last[region % RegionCount]; }
        public static string[] Cities(int region) { return _city[region % RegionCount]; }
        public static string[] ClubPrefixes(int region) { return _clubPrefix[region % RegionCount]; }
        public static string[] ClubSuffixes(int region) { return _clubSuffix[region % RegionCount]; }

        /// <summary>Stadium name components, shared across regions.</summary>
        public static readonly string[] StadiumWords =
        {
            "Park", "Stadium", "Arena", "Ground", "Field", "Bowl", "Coliseum", "Stadion"
        };
    }
}
