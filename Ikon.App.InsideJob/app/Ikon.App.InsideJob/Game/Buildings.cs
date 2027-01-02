/// <summary>The buildings made by hand. The first one opens with the page.</summary>
public static class Buildings
{
    public static IReadOnlyList<Blueprint> All { get; } = [Museum(), Hotel()];

    public static Blueprint? Find(string id) => All.FirstOrDefault(b => b.Id == id);

    private static Blueprint Museum() => new(
        "museum", "Museum of Small Wonders", Errand.Return, "painting", "the missing painting",
        "Somebody stole it years ago. You found it in your aunt's attic.",
        "Hang the painting back in the Long Gallery",
        [
            [
                "CCHGG",
                "DDHWW",
                "DDHSS",
            ],
            [
                "LLARR",
                "PPARR",
                "PPATT",
            ],
        ],
        [
            new('C', 0, "Café", "checker", "#C9785A", "#E9B08B"),
            new('H', 0, "Great Hall", "stone", "#B7A894", "#D9A07C"),
            new('G', 0, "Guard Room", "wood", "#8A5A3C", "#7FA08C"),
            new('D', 0, "Dinosaur Hall", "stone", "#8C9A8A", "#5E8C86", IsLit: false),
            new('W', 0, "Workshop", "wood", "#A9764A", "#C98A5C"),
            new('S', 0, "Stores", "stone", "#8B8490", "#8B7A9A", IsLit: false),
            new('L', 1, "Library", "carpet", "#7D3B46", "#A8604F"),
            new('A', 1, "Landing", "stone", "#B7A894", "#D9A07C"),
            new('R', 1, "Long Gallery", "wood", "#B07A48", "#3F7F78"),
            new('P', 1, "Porcelain Hall", "checker", "#5C7FA8", "#E7C9A9"),
            new('T', 1, "Attic Studio", "wood", "#9A6B45", "#D7A24F", IsLit: false),
        ],
        [
            new(0, 'C', '.', DoorKind.Door, 0.85f), new(0, 'H', '.', DoorKind.Locked), new(0, 'S', '.', DoorKind.Locked, 0.75f),
            new(0, 'C', 'H', DoorKind.Arch), new(0, 'D', 'H', DoorKind.Arch, 0.68f), new(0, 'C', 'D', DoorKind.Door, 0.2f),
            new(0, 'H', 'G', DoorKind.Door), new(0, 'H', 'W', DoorKind.Door, 0.6f), new(0, 'H', 'S', DoorKind.Door, 0.6f), new(0, 'W', 'S', DoorKind.Door, 0.75f),
            new(1, 'L', 'A', DoorKind.Door, 0.6f), new(1, 'P', 'A', DoorKind.Arch, 0.6f), new(1, 'L', 'P', DoorKind.Door, 0.2f),
            new(1, 'A', 'R', DoorKind.Arch, 0.75f), new(1, 'A', 'T', DoorKind.Door, 0.6f), new(1, 'R', 'T', DoorKind.Door, 0.8f),
        ],
        [
            // Café
            new(0, 'C', "counter", 2, 0), new(0, 'C', "counter", 4, 0), new(0, 'C', "fridge", 6, 0), new(0, 'C', "cafe", 1, 3), new(0, 'C', "cafe", 7, 3), new(0, 'C', "cake", 4, 3), new(0, 'C', "plant", 9, 0), new(0, 'C', "pendant", 4, 2), new(0, 'C', "basket", 0, 1),
            // Great Hall
            new(0, 'H', "runner", 2, 8), new(0, 'H', "column", 0, 4), new(0, 'H', "column", 4, 4), new(0, 'H', "column", 0, 13), new(0, 'H', "column", 4, 13), new(0, 'H', "statue", 2, 6), new(0, 'H', "bench", 0, 6, 3), new(0, 'H', "plant", 4, 9), new(0, 'H', "pendant", 2, 4), new(0, 'H', "pendant", 2, 11),
            // Guard Room
            new(0, 'G', "desk", 4, 1), new(0, 'G', "sofa", 7, 0), new(0, 'G', "clock", 2, 0), new(0, 'G', "wardrobe", 5, 4, 2), new(0, 'G', "lamp", 9, 0), new(0, 'G', "rug", 5, 1), new(0, 'G', "plant", 9, 4), new(0, 'G', "pendant", 3, 2),
            // Dinosaur Hall
            new(0, 'D', "dinosaur", 2, 4), new(0, 'D', "case", 1, 1), new(0, 'D', "case", 4, 1), new(0, 'D', "case", 7, 1), new(0, 'D', "crates", 0, 8, 3), new(0, 'D', "barrel", 1, 9), new(0, 'D', "bench", 4, 8, 2), new(0, 'D', "armour", 9, 0), new(0, 'D', "armour", 9, 9, 2), new(0, 'D', "tree", 0, 0), new(0, 'D', "pendant", 5, 2), new(0, 'D', "globe", 8, 8),
            // Workshop
            new(0, 'W', "table", 3, 1), new(0, 'W', "table", 6, 1), new(0, 'W', "shelf", 3, 4, 2), new(0, 'W', "machine", 8, 0), new(0, 'W', "crates", 0, 0), new(0, 'W', "lamp", 9, 2), new(0, 'W', "pendant", 4, 2), new(0, 'W', "statue", 5, 4),
            // Stores
            new(0, 'S', "shelf", 3, 0), new(0, 'S', "crates", 0, 0), new(0, 'S', "barrel", 9, 0), new(0, 'S', "crates", 4, 3), new(0, 'S', "sacks", 9, 4), new(0, 'S', "shelf", 9, 1, 1), new(0, 'S', "pendant", 6, 2), new(0, 'S', "boat", 0, 3),
            // Library
            new(1, 'L', "bookcase", 0, 0), new(1, 'L', "bookcase", 2, 0), new(1, 'L', "bookcase", 6, 0), new(1, 'L', "bookcase", 5, 4, 2), new(1, 'L', "bookcase", 7, 4, 2), new(1, 'L', "armchair", 3, 2, 3), new(1, 'L', "globe", 0, 4), new(1, 'L', "rug", 3, 1), new(1, 'L', "lamp", 4, 0), new(1, 'L', "desk", 5, 2), new(1, 'L', "pendant", 7, 2),
            // Landing
            new(1, 'A', "runner", 2, 6), new(1, 'A', "column", 0, 3), new(1, 'A', "column", 4, 3), new(1, 'A', "bench", 0, 6, 3), new(1, 'A', "plant", 0, 14), new(1, 'A', "statue", 4, 14), new(1, 'A', "pendant", 2, 3), new(1, 'A', "pendant", 2, 10), new(1, 'A', "wardrobe", 1, 14, 2), new(1, 'A', "clock", 4, 5, 1),
            // Long Gallery
            new(1, 'R', "painting", 1, 0), new(1, 'R', "painting", 7, 0), new(1, 'R', "painting", 9, 2, 1), new(1, 'R', "painting", 9, 6, 1), new(1, 'R', "painting", 0, 1, 3), new(1, 'R', "screen", 3, 4), new(1, 'R', "bench", 5, 2, 2), new(1, 'R', "statue", 2, 2), new(1, 'R', "statue", 8, 4), new(1, 'R', "case", 6, 6), new(1, 'R', "case", 3, 7), new(1, 'R', "plant", 9, 0), new(1, 'R', "plant", 0, 9), new(1, 'R', "rug", 4, 1), new(1, 'R', "pendant", 4, 1), new(1, 'R', "pendant", 7, 7), new(1, 'R', "screen", 6, 8),
            // Porcelain Hall
            new(1, 'P', "case", 2, 2), new(1, 'P', "case", 5, 2), new(1, 'P', "case", 2, 5), new(1, 'P', "case", 5, 5), new(1, 'P', "statue", 8, 8), new(1, 'P', "screen", 1, 8), new(1, 'P', "aquarium", 5, 9, 2), new(1, 'P', "shelf", 0, 3, 3), new(1, 'P', "pendant", 4, 4), new(1, 'P', "armour", 9, 0), new(1, 'P', "column", 7, 4), new(1, 'P', "mirror", 4, 0),
            // Attic Studio
            new(1, 'T', "piano", 2, 0), new(1, 'T', "table", 5, 3), new(1, 'T', "painting", 4, 0), new(1, 'T', "crates", 0, 0), new(1, 'T', "sofa", 6, 0), new(1, 'T', "barrel", 0, 4), new(1, 'T', "lamp", 9, 4), new(1, 'T', "plant", 8, 4),
            // Garden
            new(0, '.', "tree", 1, 2), new(0, '.', "tree", 2, 12), new(0, '.', "tree", 33, 3), new(0, '.', "tree", 32, 15), new(0, '.', "lantern", 13, 22), new(0, '.', "lantern", 21, 22), new(0, '.', "bench", 24, 21, 2), new(0, '.', "fountain", 27, 21), new(0, '.', "tree", 8, 23), new(0, '.', "lantern", 3, 7), new(0, '.', "lantern", 5, 23),
        ],
        new(1, 'R', "painting", 4, 0),
        [new(0, 'C', "mop", 9, 2), new(0, 'W', "toolbox", 8, 3), new(0, 'D', "clipboard", 9, 3)],
        new(0, 'H', "stairs", 1, 1),
        new(0, 'S', "lift", 8, 2),
        [
            new("Bram", 0, "Bill", "round", "#3F6FB5", 6,
                "Bram has been here for thirty years. He is gentle, a little deaf and always hungry, and he loves to be asked about the dinosaur, whom he calls Doris.",
                "The café closes at six. The cleaner is called Ines and comes on Thursdays, and today is Tuesday. The lift has been making a noise all week and a repair was promised. His supper has gone missing.",
                [new('H', 2, 8, 2.5f, 0), new('D', 8, 6, 4), new('C', 6, 3, 4, 2), new('H', 1, 10, 2), new('W', 5, 3, 3, 0)]),
            new("Pip", 0, "Charlie", "tall", "#D8873A", 8,
                "Pip is in his first week. He is polite, easily worried and wants to do everything right. He has not met most of the staff and is ashamed to say so.",
                "Nobody has told him who works at night. He was told to be nice to inspectors. He keeps forgetting the code of the stores.",
                [new('S', 7, 2, 3), new('W', 8, 3, 3), new('H', 3, 12, 3, 2), new('G', 3, 3, 4)]),
            new("Odile", 1, "Alice", "small", "#8E3F63", 2,
                "Odile runs the night shift. She is exact, dry and fond of rules, and secretly writes romantic novels in the library.",
                "Every visitor at night is on her list, and tonight's list is empty but for a plumber. The painting's place in the Long Gallery has been bare for eleven years, and she still dusts the hook.",
                [new('A', 2, 9, 3, 2), new('R', 7, 3, 4, 2), new('R', 2, 8, 3, 1), new('A', 3, 7, 2, 1), new('P', 7, 6, 4), new('L', 6, 3, 5, 0)]),
        ],
        ["Did you eat my sandwich?", "Doris moved. I swear.", "Is that a new hat?", "My cat snores louder than you.", "Only six more hours.", "Who waters all these plants?"]);

    private static Blueprint Hotel() => new(
        "hotel", "Hotel Pamplemousse", Errand.Fetch, "cat", "your cat Biscuit",
        "Biscuit has checked herself into the best suite and won't come home.",
        "Fetch your cat from the Royal Suite",
        [
            [
                "KKBBRR",
                "OOBBLL",
                "GGGGLL",
            ],
            [
                "112233",
                "NNNNNN",
                "445566",
            ],
        ],
        [
            new('K', 0, "Kitchen", "checker", "#5E9C8F", "#F0C9A0"),
            new('B', 0, "Ballroom", "wood", "#C08A50", "#B5505E", IsLit: false, LampColor: "#FFD08A"),
            new('R', 0, "Restaurant", "carpet", "#A8424F", "#E3A05F"),
            new('O', 0, "Laundry", "tiles", "#9DB7BD", "#7FB0B5"),
            new('L', 0, "Lobby", "checker", "#D9A15F", "#E58F76"),
            new('G', 0, "Winter Garden", "stone", "#A3AD8C", "#5E9A74", LampColor: "#FFDF9A"),
            new('1', 1, "Coral Room", "carpet", "#D77A61", "#F0B596", IsLit: false),
            new('2', 1, "Lemon Room", "carpet", "#D9B24A", "#F0D79A"),
            new('3', 1, "Royal Suite", "carpet", "#6E4A8A", "#C46F8E", LampColor: "#FFC07A"),
            new('N', 1, "Corridor", "carpet", "#B2433F", "#E8B27A"),
            new('4', 1, "Linen Room", "tiles", "#A9B8B4", "#8FB3A5", IsLit: false),
            new('5', 1, "Mint Room", "carpet", "#5FA58A", "#A9D3B5"),
            new('6', 1, "Sky Room", "carpet", "#5C86B8", "#A7C6DE", IsLit: false),
        ],
        [
            new(0, 'L', '.', DoorKind.Locked), new(0, 'O', '.', DoorKind.Door, 0.5f), new(0, 'G', '.', DoorKind.Locked, 0.5f),
            new(0, 'K', 'B', DoorKind.Door, 0.6f), new(0, 'K', 'O', DoorKind.Door, 0.7f), new(0, 'O', 'G', DoorKind.Door, 0.3f), new(0, 'O', 'B', DoorKind.Door, 0.5f),
            new(0, 'B', 'R', DoorKind.Arch, 0.6f), new(0, 'B', 'G', DoorKind.Arch, 0.5f), new(0, 'B', 'L', DoorKind.Door, 0.5f), new(0, 'R', 'L', DoorKind.Arch, 0.5f), new(0, 'G', 'L', DoorKind.Arch, 0.5f),
            new(1, '1', 'N', DoorKind.Door, 0.7f), new(1, '2', 'N', DoorKind.Door, 0.3f), new(1, '3', 'N', DoorKind.Locked, 0.35f), new(1, '4', 'N', DoorKind.Door, 0.4f), new(1, '5', 'N', DoorKind.Door, 0.7f), new(1, '6', 'N', DoorKind.Door, 0.3f),
            new(1, '2', '3', DoorKind.Door, 0.7f), new(1, '1', '2', DoorKind.Door, 0.3f), new(1, '5', '6', DoorKind.Door, 0.5f),
        ],
        [
            // Kitchen
            new(0, 'K', "counter", 1, 0), new(0, 'K', "stove", 3, 0), new(0, 'K', "stove", 4, 0), new(0, 'K', "sink", 5, 0), new(0, 'K', "counter", 6, 0), new(0, 'K', "fridge", 9, 0), new(0, 'K', "table", 3, 2), new(0, 'K', "table", 5, 2), new(0, 'K', "sacks", 0, 4), new(0, 'K', "shelf", 0, 1, 3), new(0, 'K', "pendant", 4, 2),
            // Ballroom
            new(0, 'B', "piano", 1, 1), new(0, 'B', "column", 2, 5), new(0, 'B', "column", 7, 5), new(0, 'B', "column", 7, 2), new(0, 'B', "screen", 4, 0), new(0, 'B', "pendant", 3, 4), new(0, 'B', "pendant", 6, 7), new(0, 'B', "plant", 9, 0), new(0, 'B', "bench", 0, 4, 3), new(0, 'B', "mirror", 7, 0), new(0, 'B', "barrel", 0, 9),
            // Restaurant
            new(0, 'R', "cafe", 2, 1), new(0, 'R', "cafe", 5, 1), new(0, 'R', "cafe", 8, 1), new(0, 'R', "cafe", 2, 3), new(0, 'R', "aquarium", 5, 3), new(0, 'R', "trolley", 9, 3), new(0, 'R', "pendant", 3, 2), new(0, 'R', "pendant", 7, 2), new(0, 'R', "plant", 0, 0),
            // Laundry
            new(0, 'O', "machine", 2, 0), new(0, 'O', "machine", 4, 0), new(0, 'O', "basket", 1, 2), new(0, 'O', "basket", 6, 3), new(0, 'O', "shelf", 7, 4, 2), new(0, 'O', "table", 3, 2), new(0, 'O', "pendant", 5, 1), new(0, 'O', "sacks", 9, 0),
            // Lobby
            new(0, 'L', "counter", 5, 2), new(0, 'L', "counter", 7, 2), new(0, 'L', "sofa", 2, 7, 2), new(0, 'L', "rug", 2, 5), new(0, 'L', "armchair", 1, 5, 3), new(0, 'L', "plant", 0, 0), new(0, 'L', "plant", 9, 9), new(0, 'L', "clock", 9, 4, 1), new(0, 'L', "bell", 9, 2), new(0, 'L', "pendant", 5, 5), new(0, 'L', "wardrobe", 2, 9, 2), new(0, 'L', "statue", 0, 9), new(0, 'L', "lamp", 9, 0),
            // Winter Garden
            new(0, 'G', "tree", 2, 1), new(0, 'G', "tree", 6, 3), new(0, 'G', "tree", 12, 1), new(0, 'G', "tree", 17, 3), new(0, 'G', "fountain", 9, 2), new(0, 'G', "plant", 4, 4), new(0, 'G', "plant", 14, 4), new(0, 'G', "plant", 0, 4), new(0, 'G', "bench", 3, 2, 2), new(0, 'G', "lantern", 8, 1), new(0, 'G', "lantern", 15, 2), new(0, 'G', "plant", 7, 0), new(0, 'G', "plant", 18, 0),
            // Rooms upstairs
            new(1, '1', "bed", 1, 0), new(1, '1', "wardrobe", 4, 0), new(1, '1', "armchair", 8, 0), new(1, '1', "lamp", 0, 0), new(1, '1', "rug", 3, 1), new(1, '1', "plant", 0, 4), new(1, '1', "pendant", 5, 2),
            new(1, '2', "bed", 4, 0), new(1, '2', "bath", 1, 0), new(1, '2', "lamp", 6, 0), new(1, '2', "desk", 7, 0), new(1, '2', "rug", 4, 1), new(1, '2', "screen", 6, 3), new(1, '2', "plant", 0, 4),
            new(1, '3', "bed", 6, 0), new(1, '3', "lamp", 5, 0), new(1, '3', "sofa", 1, 0), new(1, '3', "wardrobe", 9, 2, 1), new(1, '3', "rug", 5, 1), new(1, '3', "mirror", 4, 0), new(1, '3', "piano", 5, 3), new(1, '3', "plant", 9, 4), new(1, '3', "pendant", 3, 2),
            new(1, '4', "shelf", 0, 4, 2), new(1, '4', "shelf", 2, 4, 2), new(1, '4', "shelf", 6, 4, 2), new(1, '4', "basket", 8, 4), new(1, '4', "basket", 9, 1), new(1, '4', "trolley", 1, 1), new(1, '4', "pendant", 5, 2),
            new(1, '5', "bed", 2, 3, 2), new(1, '5', "lamp", 1, 4), new(1, '5', "desk", 5, 4, 2), new(1, '5', "armchair", 8, 4, 2), new(1, '5', "rug", 1, 1), new(1, '5', "bath", 0, 0),
            new(1, '6', "bed", 5, 3, 2), new(1, '6', "wardrobe", 1, 4, 2), new(1, '6', "globe", 9, 4), new(1, '6', "telescope", 8, 1), new(1, '6', "rug", 4, 1), new(1, '6', "pendant", 6, 2),
            // Corridor
            new(1, 'N', "armour", 2, 0), new(1, 'N', "plant", 9, 0), new(1, 'N', "clock", 16, 0), new(1, 'N', "armour", 20, 4, 2), new(1, 'N', "plant", 11, 4), new(1, 'N', "bench", 18, 0), new(1, 'N', "statue", 14, 4), new(1, 'N', "column", 8, 2), new(1, 'N', "column", 21, 2), new(1, 'N', "pendant", 5, 2), new(1, 'N', "pendant", 15, 2), new(1, 'N', "pendant", 24, 2), new(1, 'N', "trolley", 28, 0), new(1, 'N', "wardrobe", 6, 4, 2), new(1, 'N', "screen", 26, 3),
            // Garden
            new(0, '.', "tree", 1, 3), new(0, '.', "tree", 2, 15), new(0, '.', "tree", 38, 4), new(0, '.', "tree", 37, 17), new(0, '.', "lantern", 28, 21), new(0, '.', "lantern", 32, 21), new(0, '.', "lantern", 3, 10), new(0, '.', "bench", 16, 22, 2), new(0, '.', "tree", 10, 23), new(0, '.', "tree", 22, 22),
        ],
        new(1, '3', "cat", 7, 2),
        [new(0, 'O', "mop", 0, 0), new(0, 'K', "tray", 8, 1), new(0, 'R', "flowers", 0, 3)],
        new(0, 'L', "stairs", 8, 7),
        new(0, 'O', "lift", 0, 4),
        [
            new("Gustave", 0, "Callum", "tall", "#2F5D4F", 4,
                "Gustave is the night porter. He is proud, weary and theatrical, and speaks of the hotel as if it were an opera.",
                "The hotel is half empty. A guest in the Sky Room has complained about the soup. No deliveries come after ten. The laundry is always running late, and it is not his fault.",
                [new('L', 6, 4, 4, 0), new('R', 6, 2, 3), new('B', 5, 3, 3), new('G', 13, 2, 3), new('L', 4, 4, 2, 1)]),
            new("Mimi", 0, "Jessica", "broad", "#C2557A", 6,
                "Mimi is the kitchen's night guard and has decided that nobody steals her pastries again. She laughs loudly and forgives quickly.",
                "Room service ends at midnight, and it is a quarter to twelve. The laundry's new helper has not turned up. She has flour on her sleeves and hopes that nobody asks why.",
                [new('K', 6, 3, 5, 2), new('O', 5, 3, 3), new('G', 4, 0, 3), new('B', 3, 7, 3), new('K', 2, 3, 3)]),
            new("Mr Finch", 1, "Daniel", "small", "#4C5BA6", 3,
                "Mr Finch is the hotel's detective. He has read every crime novel and suspects everybody, most of all the innocent. He is delighted when a story is good.",
                "The Royal Suite is empty tonight, or so the book says, and yet there is purring. The Mint Room asked for fresh towels. Somebody has been leaving fish bones in the corridor.",
                [new('N', 3, 2, 3, 3), new('N', 13, 2, 3), new('5', 6, 2, 3), new('N', 25, 2, 4, 1), new('2', 5, 3, 3)]),
        ],
        ["I heard purring again.", "The soup was perfectly fine.", "Do you like my moustache?", "Somebody ate the mints.", "A ghost would at least tip.", "Smell that? Lavender."]);
}
