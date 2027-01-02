/// <summary>How a suspect looks. The page draws them from these parts (frontend-node/src/lib/alibi/figure.tsx).</summary>
public sealed record Look(Body Body, Skin Skin, Hair Hair, HairColor HairColor, Hat Hat, Glasses Glasses, FacialHair FacialHair, Outfit Outfit, Cloth Cloth, Cloth Trim);

public enum Body { Tall, Round, Small, Sturdy }

public enum Skin { Porcelain, Peach, Honey, Bronze, Umber, Ebony }

public enum Hair { None, Short, Curly, Bun, Long, Bob, Spiky, Afro }

public enum HairColor { Black, Brown, Ginger, Blond, Grey, White }

public enum Hat { None, Chef, Straw, Beret, Captain, Top, Flowers, Cap, Headscarf }

public enum Glasses { None, Round, Square, Monocle }

public enum FacialHair { None, Moustache, Beard }

public enum Outfit { Apron, Suit, Dress, Overalls, Jumper, Coat, Uniform }

public enum Cloth { Poppy, Teal, Butter, Pink, Plum, Leaf, Sky, Cream }

/// <summary>What a suspect's face and body show.</summary>
public enum Mood { Calm, Amused, Proud, Offended, Nervous, Sad, Thinking, Listening, Shocked }
