using System;
using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>Progress callback so the loading screen can show something honest.</summary>
    public delegate void GenerationProgress(string stage, float fraction);

    /// <summary>
    /// Builds a complete football world from a seed.
    ///
    /// The alternative — shipping 32,000 hand-authored players — would add tens of megabytes to
    /// the APK and still be a fixed universe. Generating from a seed keeps the download small,
    /// makes every career genuinely different, and means adding a country is one row of data.
    /// </summary>
    public static class WorldGenerator
    {
        /// <summary>name | confederation | naming region | reputation | tiers</summary>
        private static readonly string[] NationSource =
        {
            "England|0|0|200|2", "Spain|0|1|196|2", "Italy|0|2|190|2", "Germany|0|3|190|2",
            "France|0|4|184|2", "Portugal|0|1|176|2", "Netherlands|0|14|170|2", "Belgium|0|14|162|2",
            "Turkey|0|8|158|2", "Russia|0|6|154|2", "Ukraine|0|6|146|2", "Scotland|0|0|140|2",
            "Switzerland|0|3|142|2", "Austria|0|3|140|2", "Greece|0|8|138|2", "Denmark|0|5|138|2",
            "Sweden|0|5|135|2", "Norway|0|5|133|2", "Czechia|0|6|132|2", "Croatia|0|7|132|2",
            "Poland|0|6|130|2", "Serbia|0|7|128|2", "Romania|0|7|122|2", "Hungary|0|6|118|1",
            "Bulgaria|0|7|115|1", "Republic of Ireland|0|0|112|1", "Slovenia|0|7|112|1",
            "Slovakia|0|6|112|1", "Cyprus|0|8|112|1", "Finland|0|5|110|1", "Bosnia|0|7|110|1",
            "Iceland|0|5|100|1", "Belarus|0|6|104|1", "Israel|0|8|116|1", "Kazakhstan|0|6|104|1",
            "Brazil|1|12|192|2", "Argentina|1|12|186|2", "Mexico|4|12|156|2", "Uruguay|1|12|150|2",
            "Colombia|1|12|150|2", "Chile|1|12|145|2", "Ecuador|1|12|138|2", "Paraguay|1|12|138|2",
            "Peru|1|12|132|1", "Bolivia|1|12|118|1", "Venezuela|1|12|118|1",
            "Morocco|2|9|146|2", "Egypt|2|9|145|2", "Algeria|2|9|138|2", "Tunisia|2|9|135|2",
            "Nigeria|2|10|132|2", "Ghana|2|10|128|2", "Senegal|2|10|128|2", "Ivory Coast|2|10|126|2",
            "South Africa|2|11|128|2", "Cameroon|2|10|122|1", "DR Congo|2|10|115|1",
            "Mali|2|10|112|1", "Kenya|2|11|108|1", "Tanzania|2|11|106|1", "Zambia|2|11|104|1",
            "Zimbabwe|2|11|102|1", "Uganda|2|11|101|1", "Burkina Faso|2|10|108|1",
            "Japan|3|13|156|2", "South Korea|3|13|150|2", "Saudi Arabia|3|9|148|2",
            "Iran|3|8|132|2", "Qatar|3|9|132|1", "United Arab Emirates|3|9|130|1",
            "China|3|13|128|2", "Uzbekistan|3|6|115|1", "Thailand|3|13|112|1",
            "Vietnam|3|13|108|1", "India|3|15|105|1", "Iraq|3|9|110|1", "Jordan|3|9|104|1",
            "Australia|5|15|136|1", "New Zealand|5|15|100|1",
            "United States|4|15|146|2", "Canada|4|15|115|1", "Costa Rica|4|12|116|1",
            "Honduras|4|12|108|1", "Jamaica|4|15|105|1", "Panama|4|12|106|1"
        };

        private static readonly string[] TierSuffix =
        {
            "Premier Division", "Championship", "First Division", "Second Division"
        };

        /// <summary>Squad template: the positions every club fills before any extras.</summary>
        private static readonly Position[] SquadTemplate =
        {
            Position.GK, Position.GK, Position.GK,
            Position.DC, Position.DC, Position.DC, Position.DC,
            Position.DL, Position.DL, Position.DR, Position.DR,
            Position.DM, Position.DM,
            Position.MC, Position.MC, Position.MC,
            Position.AML, Position.AMR,
            Position.ST, Position.ST
        };

        private static readonly Position[] ExtraPositions =
        {
            Position.AMC, Position.ST, Position.MC, Position.DC, Position.WBL, Position.WBR,
            Position.ML, Position.MR, Position.AML, Position.AMR
        };

        public static WorldDatabase Generate(ulong seed, GenerationProgress progress)
        {
            Rng rng = new Rng(seed);

            WorldDatabase db = new WorldDatabase();
            db.Seed = seed;
            db.Today = GameDate.FromYmd(2026, 7, 1);
            db.Names = new NameBank(8192);
            db.Nations = new NationTable(128);
            db.Competitions = new CompetitionTable(512);
            db.Clubs = new ClubTable(4096);
            db.Players = new PlayerTable(48000);
            db.Staff = new StaffTable(12000);
            db.Careers = new CareerHistory(8192);

            Report(progress, "Mapping the football world", 0.02f);
            BuildNations(db, rng);

            Report(progress, "Founding competitions", 0.10f);
            BuildLeaguesAndCups(db, rng);
            BuildContinentalCups(db, rng);

            Report(progress, "Founding clubs", 0.22f);
            BuildClubs(db, rng, progress);

            Report(progress, "Signing footballers", 0.45f);
            BuildSquads(db, rng, progress);

            Report(progress, "Hiring staff", 0.88f);
            BuildStaff(db, rng);

            Report(progress, "Settling old scores", 0.95f);
            BuildRivalries(db, rng);

            Report(progress, "Balancing the books", 0.98f);
            BuildFinances(db);

            db.Standings = new LeagueStandings[db.Competitions.Count];
            db.Cups = new CupState[db.Competitions.Count];

            Report(progress, "Ready", 1f);
            return db;
        }

        private static void Report(GenerationProgress progress, string stage, float fraction)
        {
            if (progress != null) progress(stage, fraction);
        }

        // ---- nations ----------------------------------------------------------

        private static void BuildNations(WorldDatabase db, Rng rng)
        {
            for (int i = 0; i < NationSource.Length; i++)
            {
                string[] parts = NationSource[i].Split('|');
                int n = db.Nations.Add();
                db.Nations.Name[n] = db.Names.Intern(parts[0]);
                db.Nations.Confederation[n] = byte.Parse(parts[1]);
                db.Nations.NameRegion[n] = byte.Parse(parts[2]);
                db.Nations.Reputation[n] = short.Parse(parts[3]);
                db.Nations.LeagueCount[n] = byte.Parse(parts[4]);
            }
        }

        // ---- competitions -----------------------------------------------------

        private static void BuildLeaguesAndCups(WorldDatabase db, Rng rng)
        {
            for (int n = 0; n < db.Nations.Count; n++)
            {
                string nationName = db.Names.Get(db.Nations.Name[n]);
                int tiers = db.Nations.LeagueCount[n];
                int previous = -1;

                for (int tier = 1; tier <= tiers; tier++)
                {
                    int c = db.Competitions.Add();
                    db.Competitions.Name[c] = db.Names.Intern(nationName + " " + TierSuffix[tier - 1]);
                    db.Competitions.Kind[c] = (byte)CompetitionKind.League;
                    db.Competitions.Nation[c] = (short)n;
                    db.Competitions.Confederation[c] = db.Nations.Confederation[n];
                    db.Competitions.Tier[c] = (byte)tier;
                    db.Competitions.Reputation[c] = (short)MathX.Clamp(
                        db.Nations.Reputation[n] - (tier - 1) * 35, 40, 200);
                    db.Competitions.RoundsPerSeason[c] = 2;

                    if (tier == 1)
                    {
                        db.Nations.TopLeague[n] = c;
                        db.Competitions.ContinentalSlots[c] =
                            (byte)(db.Nations.Reputation[n] >= 170 ? 4 :
                                   db.Nations.Reputation[n] >= 140 ? 3 :
                                   db.Nations.Reputation[n] >= 120 ? 2 : 1);
                        db.Competitions.SecondaryContinentalSlots[c] = 2;
                    }

                    if (previous >= 0)
                    {
                        db.Competitions.PromotesTo[c] = previous;
                        db.Competitions.RelegatesTo[previous] = c;
                        db.Competitions.PromotionSlots[c] = 3;
                        db.Competitions.RelegationSlots[previous] = 3;
                    }

                    long baseMoney = 400000L * MathX.Max(1, db.Competitions.Reputation[c] - 40);
                    db.Competitions.PrizeMoneyWinner[c] = baseMoney;
                    db.Competitions.PrizeMoneyPerPosition[c] = baseMoney / 25;

                    previous = c;
                }

                // Every modelled nation gets a knockout cup open to all its clubs.
                int cup = db.Competitions.Add();
                db.Competitions.Name[cup] = db.Names.Intern(nationName + " Cup");
                db.Competitions.Kind[cup] = (byte)CompetitionKind.DomesticCup;
                db.Competitions.Nation[cup] = (short)n;
                db.Competitions.Confederation[cup] = db.Nations.Confederation[n];
                db.Competitions.Tier[cup] = 1;
                db.Competitions.Reputation[cup] = (short)MathX.Clamp(db.Nations.Reputation[n] - 10, 40, 200);
                db.Competitions.PrizeMoneyWinner[cup] = 200000L * MathX.Max(1, db.Nations.Reputation[n] - 40);
                db.Nations.Cup[n] = cup;
            }
        }

        private static void BuildContinentalCups(WorldDatabase db, Rng rng)
        {
            for (int conf = 0; conf < Confederations.Count; conf++)
            {
                int c = db.Competitions.Add();
                db.Competitions.Name[c] = db.Names.Intern(Confederations.ContinentalCupNames[conf]);
                db.Competitions.Kind[c] = (byte)CompetitionKind.Continental;
                db.Competitions.Nation[c] = -1;
                db.Competitions.Confederation[c] = (byte)conf;
                db.Competitions.Reputation[c] = (short)(conf == 0 ? 200 : conf == 1 ? 175 : 150);
                db.Competitions.PrizeMoneyWinner[c] = conf == 0 ? 90000000L : 25000000L;

                int secondary = db.Competitions.Add();
                db.Competitions.Name[secondary] = db.Names.Intern(
                    Confederations.Names[conf] + " Challenge Cup");
                db.Competitions.Kind[secondary] = (byte)CompetitionKind.ContinentalSecondary;
                db.Competitions.Nation[secondary] = -1;
                db.Competitions.Confederation[secondary] = (byte)conf;
                db.Competitions.Reputation[secondary] = (short)(db.Competitions.Reputation[c] - 40);
                db.Competitions.PrizeMoneyWinner[secondary] = db.Competitions.PrizeMoneyWinner[c] / 4;
            }
        }

        // ---- clubs ------------------------------------------------------------

        private static void BuildClubs(WorldDatabase db, Rng rng, GenerationProgress progress)
        {
            List<string> usedNames = new List<string>(64);

            for (int c = 0; c < db.Competitions.Count; c++)
            {
                if (!db.Competitions.IsLeague(c)) continue;

                int nation = db.Competitions.Nation[c];
                int region = db.Nations.NameRegion[nation];
                int tier = db.Competitions.Tier[c];
                int leagueRep = db.Competitions.Reputation[c];

                int size = leagueRep >= 150 ? 20 : leagueRep >= 110 ? 18 : 14;
                if (tier > 1) size = MathX.Max(12, size - 2);

                string[] cities = NameData.Cities(region);
                string[] prefixes = NameData.ClubPrefixes(region);
                string[] suffixes = NameData.ClubSuffixes(region);

                usedNames.Clear();

                for (int i = 0; i < size; i++)
                {
                    int club = db.Clubs.Add();

                    string city = cities[(i * 3 + tier * 7 + nation) % cities.Length];
                    string name = ComposeClubName(rng, city, prefixes, suffixes, usedNames);
                    usedNames.Add(name);

                    db.Clubs.Name[club] = db.Names.Intern(name);
                    db.Clubs.ShortName[club] = db.Names.Intern(ShortenName(city));
                    db.Clubs.StadiumName[club] = db.Names.Intern(
                        city + " " + rng.Pick(NameData.StadiumWords));
                    db.Clubs.Nation[club] = (short)nation;
                    db.Clubs.League[club] = c;
                    db.Clubs.FoundedYear[club] = (short)rng.Range(1885, 1985);

                    // Within a league, reputation is spread so the table has a real shape rather
                    // than eighteen identical teams.
                    float spread = rng.Gaussian(0f, 1f);
                    int rep = MathX.Clamp(
                        MathX.RoundToInt(leagueRep - 12 + spread * 14f), 25, 200);
                    db.Clubs.Reputation[club] = (short)rep;

                    db.Clubs.StadiumCapacity[club] = MathX.Clamp(
                        MathX.RoundToInt(rep * rep * 2.4f + rng.Range(-4000f, 6000f)), 2500, 92000);

                    db.Clubs.TrainingFacilities[club] = FacilityRoll(rng, rep);
                    db.Clubs.YouthFacilities[club] = FacilityRoll(rng, rep);
                    db.Clubs.YouthRecruitment[club] = FacilityRoll(rng, rep);
                    db.Clubs.ScoutingRange[club] = FacilityRoll(rng, rep);

                    db.Clubs.Philosophy[club] = (byte)rng.Next(6);
                    db.Clubs.Negotiation[club] = (byte)rng.Next(6);
                    db.Clubs.TacticalIdentity[club] = (byte)rng.Next(TacticalIdentities.Count);
                    db.Clubs.SeasonTicketPrice[club] = (short)MathX.Clamp(rep * 3, 80, 900);

                    AssignColours(db, club, rng);
                    db.Competitions.Clubs[c].Add(club);
                }
            }
        }

        private static byte FacilityRoll(Rng rng, int reputation)
        {
            float centre = MathX.Remap(reputation, 25f, 200f, 4f, 17f);
            return (byte)MathX.Clamp(MathX.RoundToInt(rng.Gaussian(centre, 2.2f)), 1, 20);
        }

        private static string ComposeClubName(Rng rng, string city, string[] prefixes,
            string[] suffixes, List<string> used)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                string candidate;
                int style = rng.Next(3);
                if (style == 0) candidate = city + " " + rng.Pick(suffixes);
                else if (style == 1) candidate = rng.Pick(prefixes) + " " + city;
                else candidate = city + " " + rng.Pick(suffixes);

                if (!used.Contains(candidate)) return candidate;
            }
            return city + " " + rng.Pick(suffixes) + " " + rng.Range(1900, 1999);
        }

        private static string ShortenName(string city)
        {
            if (city.Length <= 3) return city.ToUpperInvariant();
            return city.Substring(0, 3).ToUpperInvariant();
        }

        private static void AssignColours(WorldDatabase db, int club, Rng rng)
        {
            // A small palette of saturated kit colours reads far better in the low-poly match
            // renderer than fully random RGB, which tends to produce muddy shirts.
            int[] palette =
            {
                0xD32F2F, 0x1976D2, 0xFFFFFF, 0x212121, 0x388E3C, 0xFBC02D,
                0x7B1FA2, 0xF57C00, 0x0097A7, 0x5D4037, 0x455A64, 0xC2185B
            };

            int primary = palette[rng.Next(palette.Length)];
            int secondary;
            do
            {
                secondary = palette[rng.Next(palette.Length)];
            }
            while (secondary == primary);

            db.Clubs.PrimaryColour[club] = primary;
            db.Clubs.SecondaryColour[club] = secondary;
            db.Clubs.ShortsColour[club] = rng.Chance(0.5f) ? 0xFFFFFF : 0x212121;
        }

        // ---- squads -----------------------------------------------------------

        private static void BuildSquads(WorldDatabase db, Rng rng, GenerationProgress progress)
        {
            int clubCount = db.Clubs.Count;
            for (int club = 0; club < clubCount; club++)
            {
                if ((club & 255) == 0)
                {
                    Report(progress, "Signing footballers", 0.45f + 0.43f * club / MathX.Max(1, clubCount));
                }

                int rep = db.Clubs.Reputation[club];
                int nation = db.Clubs.Nation[club];
                int squadSize = SquadTemplate.Length + rng.Range(1, 5);
                byte number = 1;

                for (int i = 0; i < squadSize; i++)
                {
                    Position position = i < SquadTemplate.Length
                        ? SquadTemplate[i]
                        : ExtraPositions[rng.Next(ExtraPositions.Length)];

                    int player = CreatePlayer(db, rng, nation, rep, position, i);
                    db.Clubs.Register(club, player, db.Players);
                    db.Players.SquadNumber[player] = number++;
                }

                AssignSquadStatus(db, club);
                db.Clubs.RecalculateWageSpend(club, db.Players);
            }
        }

        /// <summary>
        /// Creates one footballer. Ability is anchored to the club's reputation, then aged: young
        /// players sit below their potential, veterans at or past theirs. This is what makes a
        /// squad list look like a real squad rather than twenty clones.
        /// </summary>
        private static int CreatePlayer(WorldDatabase db, Rng rng, int nation, int clubReputation,
            Position position, int squadIndex)
        {
            int p = db.Players.Add();

            // Nationality: mostly local, with a foreign contingent that scales with club standing.
            int actualNation = nation;
            float foreignChance = MathX.Remap(clubReputation, 60f, 200f, 0.05f, 0.55f);
            if (rng.Chance(foreignChance)) actualNation = rng.Next(db.Nations.Count);

            int region = db.Nations.NameRegion[actualNation];
            string[] firstNames = NameData.FirstNames(region);
            string[] lastNames = NameData.LastNames(region);

            db.Players.FirstName[p] = db.Names.Intern(firstNames[rng.Next(firstNames.Length)]);
            db.Players.LastName[p] = db.Names.Intern(lastNames[rng.Next(lastNames.Length)]);
            db.Players.Nation[p] = (short)actualNation;
            db.Players.SecondNation[p] = -1;

            // Age: squad index nudges the curve so the first eleven skews to peak years and the
            // tail of the squad skews young.
            int age = squadIndex < 11
                ? MathX.Clamp(MathX.RoundToInt(rng.Gaussian(26.5f, 3.6f)), 18, 37)
                : MathX.Clamp(MathX.RoundToInt(rng.Gaussian(22.5f, 4.2f)), 16, 36);

            int birthYear = db.Today.Year - age;
            db.Players.BirthDate[p] = GameDate.FromYmd(birthYear, rng.Range(1, 13), rng.Range(1, 28)).Day;

            // Potential is drawn from club standing; current ability is potential discounted by
            // how much career the player still has left in front of him.
            float potentialCentre = MathX.Remap(clubReputation, 25f, 200f, 55f, 168f);
            int potential = MathX.Clamp(MathX.RoundToInt(rng.Gaussian(potentialCentre, 16f)), 30, 200);

            float maturity = DevelopmentCurves.MaturityAt(age);
            int current = MathX.Clamp(
                MathX.RoundToInt(potential * maturity * rng.Range(0.92f, 1.02f)), 20, potential);

            db.Players.PotentialAbility[p] = (short)potential;
            db.Players.CurrentAbility[p] = (short)current;
            db.Players.LastSeasonAbility[p] = (short)current;
            db.Players.Reputation[p] = (short)MathX.Clamp(
                MathX.RoundToInt(current * 0.85f + clubReputation * 0.15f), 10, 200);

            db.Players.Foot[p] = (byte)(rng.Chance(0.74f) ? Foot.Right : rng.Chance(0.85f) ? Foot.Left : Foot.Both);
            db.Players.Height[p] = (byte)MathX.Clamp(
                MathX.RoundToInt(rng.Gaussian(position == Position.GK ? 48f : 41f, 5f)), 20, 70);
            db.Players.Weight[p] = (byte)MathX.Clamp(MathX.RoundToInt(rng.Gaussian(37f, 5f)), 15, 60);

            db.Players.DevelopmentCurve[p] = (byte)rng.Next(DevelopmentCurves.Count);
            db.Players.Condition[p] = (byte)rng.Range(88, 101);
            db.Players.Sharpness[p] = (byte)rng.Range(55, 85);
            db.Players.Morale[p] = (byte)rng.Range(55, 90);
            db.Players.Form[p] = (byte)rng.Range(45, 75);

            GenerateAttributes(db, rng, p, position, current);
            GenerateHiddenAttributes(db, rng, p);
            GeneratePositions(db, rng, p, position);
            GenerateTraits(db, rng, p);
            GenerateContract(db, rng, p, clubReputation);

            return p;
        }

        /// <summary>
        /// Distributes a player's current ability across attributes according to the weighting for
        /// his position, so that ability and attributes always agree. Reading them back through
        /// <see cref="RoleWeights"/> reproduces roughly the ability we started from.
        /// </summary>
        private static void GenerateAttributes(WorldDatabase db, Rng rng, int p, Position position, int ability)
        {
            float[] weights = RoleWeights.For(position);

            // Ability 20..200 maps onto a mean attribute of about 4..17.
            float mean = MathX.Remap(ability, 20f, 200f, 3.5f, 17.0f);

            for (int a = 0; a < Attr.Count; a++)
            {
                float weight = weights[a];
                float target;

                if (weight > 0f)
                {
                    // Key attributes sit above the player's mean, in proportion to how key they are.
                    float emphasis = MathX.Remap(weight, 0f, 5f, 0.9f, 1.35f);
                    target = mean * emphasis;
                }
                else
                {
                    // Irrelevant attributes hover around a modest baseline: a centre back can still
                    // strike a corner, he is just not picked for it.
                    target = mean * 0.62f;
                }

                bool keeperAttr = a >= Attr.GoalkeepingStart;
                if (keeperAttr && position != Position.GK) target = rng.Range(1f, 5f);
                if (!keeperAttr && position == Position.GK && weights[a] <= 0f) target *= 0.75f;

                int value = MathX.RoundToInt(rng.Gaussian(target, 1.9f));
                db.Players.SetAttr(p, a, value);
            }
        }

        private static void GenerateHiddenAttributes(WorldDatabase db, Rng rng, int p)
        {
            for (int h = 0; h < Hidden.Count; h++)
            {
                db.Players.SetHidden(p, h, MathX.RoundToInt(rng.Gaussian(10.5f, 3.6f)));
            }
        }

        private static void GeneratePositions(WorldDatabase db, Rng rng, int p, Position natural)
        {
            db.Players.SetPositionRating(p, natural, 20);

            byte versatility = db.Players.GetHidden(p, Hidden.Versatility);
            int secondaryCount = versatility >= 15 ? 3 : versatility >= 10 ? 2 : 1;

            for (int i = 0; i < secondaryCount; i++)
            {
                Position related = RelatedPosition(rng, natural);
                if (related == natural) continue;
                int existing = db.Players.GetPositionRating(p, related);
                int value = rng.Range(9, 18);
                if (value > existing) db.Players.SetPositionRating(p, related, value);
            }

            // A goalkeeper is never a passable outfielder and vice versa.
            if (natural == Position.GK)
            {
                for (int q = 1; q < Positions.Count; q++) db.Players.SetPositionRating(p, (Position)q, 0);
            }
            else
            {
                db.Players.SetPositionRating(p, Position.GK, 0);
            }
        }

        private static Position RelatedPosition(Rng rng, Position natural)
        {
            switch (natural)
            {
                case Position.DC: return rng.Chance(0.5f) ? Position.DM : Position.DL;
                case Position.DL: return rng.Chance(0.6f) ? Position.WBL : Position.ML;
                case Position.DR: return rng.Chance(0.6f) ? Position.WBR : Position.MR;
                case Position.WBL: return rng.Chance(0.5f) ? Position.DL : Position.ML;
                case Position.WBR: return rng.Chance(0.5f) ? Position.DR : Position.MR;
                case Position.DM: return rng.Chance(0.6f) ? Position.MC : Position.DC;
                case Position.MC: return rng.Chance(0.5f) ? Position.DM : Position.AMC;
                case Position.ML: return rng.Chance(0.6f) ? Position.AML : Position.WBL;
                case Position.MR: return rng.Chance(0.6f) ? Position.AMR : Position.WBR;
                case Position.AML: return rng.Chance(0.5f) ? Position.ML : Position.ST;
                case Position.AMR: return rng.Chance(0.5f) ? Position.MR : Position.ST;
                case Position.AMC: return rng.Chance(0.5f) ? Position.MC : Position.ST;
                case Position.ST: return rng.Chance(0.5f) ? Position.AMC : Position.AML;
                default: return natural;
            }
        }

        private static void GenerateTraits(WorldDatabase db, Rng rng, int p)
        {
            int count = rng.Range(1, 4);
            for (int i = 0; i < count; i++)
            {
                db.Players.AddTrait(p, Traits.All[rng.Next(Traits.All.Length)]);
            }

            // Hidden attributes and traits should agree with each other, so the obvious ones are
            // derived rather than rolled independently.
            if (db.Players.GetHidden(p, Hidden.Professionalism) >= 16) db.Players.AddTrait(p, Trait.Professional);
            if (db.Players.GetHidden(p, Hidden.InjuryProneness) >= 16) db.Players.AddTrait(p, Trait.InjuryProne);
            if (db.Players.GetHidden(p, Hidden.Consistency) >= 16) db.Players.AddTrait(p, Trait.Consistent);
            if (db.Players.GetHidden(p, Hidden.Consistency) <= 6) db.Players.AddTrait(p, Trait.Unpredictable);
            if (db.Players.GetAttr(p, Attr.Leadership) >= 16) db.Players.AddTrait(p, Trait.Leader);
            if (db.Players.GetHidden(p, Hidden.Temperament) <= 6) db.Players.AddTrait(p, Trait.Temperamental);
        }

        private static void GenerateContract(WorldDatabase db, Rng rng, int p, int clubReputation)
        {
            int ability = db.Players.CurrentAbility[p];
            int potential = db.Players.PotentialAbility[p];
            int age = db.Players.Age(p, db.Today);

            db.Players.Value[p] = MarketValue(ability, potential, age, clubReputation);
            db.Players.Wage[p] = MathX.Max(300, MathX.RoundToInt(db.Players.Value[p] * 0.0009f));
            db.Players.ContractExpiry[p] = GameDate.FromYmd(
                db.Today.Year + rng.Range(1, 5), 6, 30).Day;
            db.Players.ReleaseClause[p] = rng.Chance(0.15f)
                ? MathX.RoundToInt(db.Players.Value[p] * rng.Range(1.6f, 3.2f))
                : 0;
        }

        /// <summary>
        /// Market value from ability, potential and age. Kept here rather than in the transfer
        /// system because the world needs valuations before any transfer logic exists.
        /// </summary>
        public static int MarketValue(int ability, int potential, int age, int clubReputation)
        {
            // Ability drives value super-linearly: the gap between 150 and 170 is worth far more
            // than the gap between 90 and 110.
            float abilityFactor = MathX.Pow(MathX.Max(1f, ability - 20f) / 100f, 3.1f);
            float baseValue = abilityFactor * 9000000f;

            // Youth premium: unrealised potential is an asset, and it decays quickly after 30.
            float potentialGap = MathX.Max(0f, potential - ability);
            float youthPremium = 1f + potentialGap * 0.014f * AgeYouthWeight(age);
            float ageFactor = AgeValueMultiplier(age);
            float leagueFactor = MathX.Remap(clubReputation, 25f, 200f, 0.55f, 1.35f);

            float value = baseValue * youthPremium * ageFactor * leagueFactor;
            return MathX.Clamp(MathX.RoundToInt(value / 1000f) * 1000, 1000, int.MaxValue / 2);
        }

        private static float AgeYouthWeight(int age)
        {
            if (age <= 18) return 1.6f;
            if (age <= 21) return 1.3f;
            if (age <= 24) return 0.9f;
            if (age <= 27) return 0.45f;
            return 0.1f;
        }

        private static float AgeValueMultiplier(int age)
        {
            if (age <= 17) return 0.72f;
            if (age <= 20) return 0.95f;
            if (age <= 23) return 1.12f;
            if (age <= 27) return 1.20f;
            if (age <= 29) return 1.00f;
            if (age <= 31) return 0.72f;
            if (age <= 33) return 0.45f;
            if (age <= 35) return 0.24f;
            return 0.10f;
        }

        private static void AssignSquadStatus(WorldDatabase db, int club)
        {
            List<int> squad = db.Clubs.Squad[club];
            // Sorting a copy of the indices by ability gives a hierarchy without touching the table.
            squad.Sort((a, b) => db.Players.CurrentAbility[b].CompareTo(db.Players.CurrentAbility[a]));

            for (int i = 0; i < squad.Count; i++)
            {
                int p = squad[i];
                int age = db.Players.Age(p, db.Today);
                SquadStatus status;

                if (i < 2) status = SquadStatus.Star;
                else if (i < 8) status = SquadStatus.Important;
                else if (i < 14) status = SquadStatus.Rotation;
                else if (i < 19) status = SquadStatus.Squad;
                else status = age <= 20 ? SquadStatus.Youth : SquadStatus.Fringe;

                db.Players.Status[p] = (byte)status;
            }
        }

        // ---- staff ------------------------------------------------------------

        private static void BuildStaff(WorldDatabase db, Rng rng)
        {
            StaffRole[] roster =
            {
                StaffRole.Manager, StaffRole.AssistantManager, StaffRole.Coach, StaffRole.Coach,
                StaffRole.GoalkeepingCoach, StaffRole.FitnessCoach, StaffRole.Physio,
                StaffRole.Scout, StaffRole.Scout, StaffRole.YouthCoach, StaffRole.Analyst
            };

            for (int club = 0; club < db.Clubs.Count; club++)
            {
                int rep = db.Clubs.Reputation[club];
                int nation = db.Clubs.Nation[club];

                for (int i = 0; i < roster.Length; i++)
                {
                    int s = CreateStaff(db, rng, nation, rep, roster[i]);
                    db.Staff.Club[s] = club;
                    if (roster[i] == StaffRole.Manager) db.Clubs.ManagerId[club] = s;
                }
            }

            // A pool of unemployed managers and scouts, so vacancies can actually be filled and so
            // the player has someone to hire.
            int freeAgents = 120;
            for (int i = 0; i < freeAgents; i++)
            {
                int nation = rng.Next(db.Nations.Count);
                StaffRole role = i % 3 == 0 ? StaffRole.Manager : (StaffRole)rng.Next(StaffRoles.Count - 1);
                CreateStaff(db, rng, nation, rng.Range(60, 150), role);
            }
        }

        private static int CreateStaff(WorldDatabase db, Rng rng, int nation, int clubReputation, StaffRole role)
        {
            int s = db.Staff.Add();
            int region = db.Nations.NameRegion[nation];
            string[] firstNames = NameData.FirstNames(region);
            string[] lastNames = NameData.LastNames(region);

            db.Staff.FirstName[s] = db.Names.Intern(firstNames[rng.Next(firstNames.Length)]);
            db.Staff.LastName[s] = db.Names.Intern(lastNames[rng.Next(lastNames.Length)]);
            db.Staff.Nation[s] = (short)nation;
            db.Staff.Role[s] = (byte)role;

            int age = MathX.Clamp(MathX.RoundToInt(rng.Gaussian(48f, 8f)), 30, 68);
            db.Staff.BirthDate[s] = GameDate.FromYmd(db.Today.Year - age, rng.Range(1, 13), rng.Range(1, 28)).Day;

            float centre = MathX.Remap(clubReputation, 25f, 200f, 6f, 16f);
            for (int a = 0; a < StaffAttr.Count; a++)
            {
                db.Staff.SetAttr(s, a, MathX.RoundToInt(rng.Gaussian(centre, 2.6f)));
            }

            db.Staff.Reputation[s] = (short)MathX.Clamp(
                MathX.RoundToInt(clubReputation * rng.Range(0.75f, 1.15f)), 20, 200);
            db.Staff.Wage[s] = MathX.Max(500, MathX.RoundToInt(db.Staff.Reputation[s] * rng.Range(40f, 140f)));
            db.Staff.ContractExpiry[s] = GameDate.FromYmd(db.Today.Year + rng.Range(1, 4), 6, 30).Day;
            db.Staff.CareerStartDate[s] = GameDate.FromYmd(db.Today.Year - rng.Range(1, 20), 7, 1).Day;

            if (role == StaffRole.Manager)
            {
                db.Staff.PreferredFormation[s] = (byte)rng.Next(FormationCatalogue.Count);
                db.Staff.TacticalIdentity[s] = (byte)rng.Next(TacticalIdentities.Count);
                db.Staff.MatchesManaged[s] = rng.Range(0, 400);
                db.Staff.Wins[s] = MathX.RoundToInt(db.Staff.MatchesManaged[s] * rng.Range(0.25f, 0.6f));
                db.Staff.Draws[s] = MathX.RoundToInt(db.Staff.MatchesManaged[s] * rng.Range(0.15f, 0.3f));
                db.Staff.Losses[s] = MathX.Max(0,
                    db.Staff.MatchesManaged[s] - db.Staff.Wins[s] - db.Staff.Draws[s]);
                db.Staff.TrophiesWon[s] = (short)rng.Range(0, 6);
            }

            if (role == StaffRole.Scout)
            {
                db.Staff.SetKnowledge(s, nation, rng.Range(12, 21));
                int extras = rng.Range(1, 4);
                for (int i = 0; i < extras; i++)
                {
                    db.Staff.SetKnowledge(s, rng.Next(db.Nations.Count), rng.Range(3, 15));
                }
            }

            return s;
        }

        // ---- rivalries and finances -------------------------------------------

        private static void BuildRivalries(WorldDatabase db, Rng rng)
        {
            for (int c = 0; c < db.Competitions.Count; c++)
            {
                if (!db.Competitions.IsLeague(c) || db.Competitions.Tier[c] != 1) continue;

                List<int> clubs = db.Competitions.Clubs[c];
                if (clubs.Count < 4) continue;

                // Rivalries pair clubs of similar standing — the ones who actually compete.
                List<int> ordered = new List<int>(clubs);
                ordered.Sort((a, b) => db.Clubs.Reputation[b].CompareTo(db.Clubs.Reputation[a]));

                for (int i = 0; i + 1 < ordered.Count; i += 2)
                {
                    db.Clubs.AddRival(ordered[i], ordered[i + 1]);
                    db.Clubs.AddRival(ordered[i + 1], ordered[i]);
                }

                // Plus one extra grudge each for the biggest two clubs in the country.
                if (ordered.Count >= 4)
                {
                    db.Clubs.AddRival(ordered[0], ordered[2]);
                    db.Clubs.AddRival(ordered[2], ordered[0]);
                    db.Clubs.AddRival(ordered[1], ordered[3]);
                    db.Clubs.AddRival(ordered[3], ordered[1]);
                }
            }
        }

        private static void BuildFinances(WorldDatabase db)
        {
            for (int club = 0; club < db.Clubs.Count; club++)
            {
                int rep = db.Clubs.Reputation[club];
                long annualRevenue = (long)rep * rep * 9000L + db.Clubs.StadiumCapacity[club] * 900L;

                db.Clubs.Balance[club] = annualRevenue / 6;
                db.Clubs.TransferBudget[club] = annualRevenue / 5;
                db.Clubs.WageBudget[club] = (int)MathX.Clamp(annualRevenue * 0.55f / 52f, 5000f, int.MaxValue / 2);

                db.Clubs.BoardExpectation[club] = (byte)ExpectationFor(db, club);
                db.Clubs.BoardConfidence[club] = 65;
                db.Clubs.FanConfidence[club] = 65;
            }
        }

        private static int ExpectationFor(WorldDatabase db, int club)
        {
            int league = db.Clubs.League[club];
            if (league < 0) return BoardExpectations.RespectableFinish;

            List<int> clubs = db.Competitions.Clubs[league];
            int better = 0;
            for (int i = 0; i < clubs.Count; i++)
            {
                if (db.Clubs.Reputation[clubs[i]] > db.Clubs.Reputation[club]) better++;
            }

            float fraction = clubs.Count <= 1 ? 0.5f : (float)better / (clubs.Count - 1);

            if (db.Competitions.Tier[league] > 1) return fraction <= 0.25f
                ? BoardExpectations.Promotion
                : BoardExpectations.RespectableFinish;

            if (fraction <= 0.08f) return BoardExpectations.WinTheLeague;
            if (fraction <= 0.20f) return BoardExpectations.ChallengeForTitle;
            if (fraction <= 0.38f) return BoardExpectations.QualifyForContinental;
            if (fraction <= 0.60f) return BoardExpectations.TopHalf;
            if (fraction <= 0.80f) return BoardExpectations.RespectableFinish;
            return BoardExpectations.AvoidRelegation;
        }
    }
}
