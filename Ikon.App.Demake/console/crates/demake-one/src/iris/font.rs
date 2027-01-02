//! The two built-in fonts, in ROM.
//!
//! IRIS has no character generator and no font RAM: a cart gets these two faces
//! and nothing else. The large one is 5x7 in a 6-pixel cell, the small one 3x5
//! in a 4-pixel cell — one glyph per console pixel grid, no anti-aliasing, no
//! sub-pixel anything.
//!
//! Both faces are stored as one byte per row, **most significant bit leftmost**,
//! so a row literal reads as the pixels it draws:
//!
//! ```text
//! 0b01110   .###.
//! 0b10001   #...#
//! ```
//!
//! Each glyph carries its own character, rather than sitting in a table
//! parallel to a charset string. A parallel array is one careless insert away
//! from shifting every glyph after it by one, and the failure looks like a font
//! bug rather than a data bug.
//!
//! A character with no glyph draws nothing **and still takes its cell**, so an
//! unsupported character leaves a space rather than reflowing the rest of the
//! line. Text is drawn at fixed pitch; the console has no kerning to lose.

/// Pixels between the left edges of two large glyphs.
pub const CELL_WIDTH: usize = 6;

/// Lit columns in a large glyph.
pub const GLYPH_WIDTH: usize = 5;

/// Rows in a large glyph.
pub const GLYPH_HEIGHT: usize = 7;

/// Pixels between the left edges of two small glyphs.
pub const TINY_CELL_WIDTH: usize = 4;

/// Lit columns in a small glyph.
pub const TINY_GLYPH_WIDTH: usize = 3;

/// Rows in a small glyph.
pub const TINY_GLYPH_HEIGHT: usize = 5;

/// Whether a column of a stored row is lit.
#[inline]
pub fn lit(row: u8, col: usize, width: usize) -> bool {
    col < width && row & (1 << (width - 1 - col)) != 0
}

/// The large glyph for a character, if the ROM has one.
///
/// Lower case is folded up: the console has one case and it is capitals.
pub fn glyph(ch: u8) -> Option<&'static [u8; GLYPH_HEIGHT]> {
    let ch = ch.to_ascii_uppercase();
    FONT.iter().find(|(c, _)| *c == ch).map(|(_, rows)| rows)
}

/// The small glyph for a character, if the ROM has one.
pub fn tiny_glyph(ch: u8) -> Option<&'static [u8; TINY_GLYPH_HEIGHT]> {
    let ch = ch.to_ascii_uppercase();
    TINY_FONT.iter().find(|(c, _)| *c == ch).map(|(_, rows)| rows)
}

/// The 5x7 face.
#[rustfmt::skip]
const FONT: [(u8, [u8; GLYPH_HEIGHT]); 51] = [
    (b'A', [0b01110, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001]),
    (b'B', [0b11110, 0b10001, 0b11110, 0b10001, 0b10001, 0b10001, 0b11110]),
    (b'C', [0b01111, 0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b01111]),
    (b'D', [0b11110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b11110]),
    (b'E', [0b11111, 0b10000, 0b11110, 0b10000, 0b10000, 0b10000, 0b11111]),
    (b'F', [0b11111, 0b10000, 0b11110, 0b10000, 0b10000, 0b10000, 0b10000]),
    (b'G', [0b01111, 0b10000, 0b10000, 0b10111, 0b10001, 0b10001, 0b01110]),
    (b'H', [0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001, 0b10001]),
    (b'I', [0b11111, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b11111]),
    (b'J', [0b00111, 0b00010, 0b00010, 0b00010, 0b00010, 0b10010, 0b01100]),
    (b'K', [0b10001, 0b10010, 0b10100, 0b11000, 0b10100, 0b10010, 0b10001]),
    (b'L', [0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b11111]),
    (b'M', [0b10001, 0b11011, 0b10101, 0b10101, 0b10001, 0b10001, 0b10001]),
    (b'N', [0b10001, 0b11001, 0b10101, 0b10011, 0b10001, 0b10001, 0b10001]),
    (b'O', [0b01110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110]),
    (b'P', [0b11110, 0b10001, 0b10001, 0b11110, 0b10000, 0b10000, 0b10000]),
    (b'Q', [0b01110, 0b10001, 0b10001, 0b10001, 0b10101, 0b10010, 0b01101]),
    (b'R', [0b11110, 0b10001, 0b10001, 0b11110, 0b10100, 0b10010, 0b10001]),
    (b'S', [0b01111, 0b10000, 0b10000, 0b01110, 0b00001, 0b00001, 0b11110]),
    (b'T', [0b11111, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100]),
    (b'U', [0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110]),
    (b'V', [0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01010, 0b00100]),
    (b'W', [0b10001, 0b10001, 0b10001, 0b10101, 0b10101, 0b11011, 0b10001]),
    (b'X', [0b10001, 0b01010, 0b00100, 0b00100, 0b00100, 0b01010, 0b10001]),
    (b'Y', [0b10001, 0b01010, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100]),
    (b'Z', [0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b10000, 0b11111]),
    (b'0', [0b01110, 0b10001, 0b10011, 0b10101, 0b11001, 0b10001, 0b01110]),
    (b'1', [0b00100, 0b01100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110]),
    (b'2', [0b01110, 0b10001, 0b00001, 0b00110, 0b01000, 0b10000, 0b11111]),
    (b'3', [0b11110, 0b00001, 0b00001, 0b01110, 0b00001, 0b00001, 0b11110]),
    (b'4', [0b00010, 0b00110, 0b01010, 0b10010, 0b11111, 0b00010, 0b00010]),
    (b'5', [0b11111, 0b10000, 0b11110, 0b00001, 0b00001, 0b10001, 0b01110]),
    (b'6', [0b01110, 0b10000, 0b10000, 0b11110, 0b10001, 0b10001, 0b01110]),
    (b'7', [0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b01000, 0b01000]),
    (b'8', [0b01110, 0b10001, 0b10001, 0b01110, 0b10001, 0b10001, 0b01110]),
    (b'9', [0b01110, 0b10001, 0b10001, 0b01111, 0b00001, 0b00001, 0b01110]),
    (b' ', [0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b00000]),
    (b'-', [0b00000, 0b00000, 0b00000, 0b11111, 0b00000, 0b00000, 0b00000]),
    (b'.', [0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b01100, 0b01100]),
    (b'!', [0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00000, 0b00100]),
    (b'?', [0b01110, 0b10001, 0b00001, 0b00110, 0b00100, 0b00000, 0b00100]),
    (b':', [0b00000, 0b01100, 0b01100, 0b00000, 0b01100, 0b01100, 0b00000]),
    (b'\'', [0b00100, 0b00100, 0b01000, 0b00000, 0b00000, 0b00000, 0b00000]),
    (b',', [0b00000, 0b00000, 0b00000, 0b00000, 0b01100, 0b00100, 0b01000]),
    (b'/', [0b00001, 0b00010, 0b00010, 0b00100, 0b01000, 0b01000, 0b10000]),
    (b'(', [0b00010, 0b00100, 0b01000, 0b01000, 0b01000, 0b00100, 0b00010]),
    (b')', [0b01000, 0b00100, 0b00010, 0b00010, 0b00010, 0b00100, 0b01000]),
    (b'>', [0b01000, 0b00100, 0b00010, 0b00001, 0b00010, 0b00100, 0b01000]),
    (b'<', [0b00010, 0b00100, 0b01000, 0b10000, 0b01000, 0b00100, 0b00010]),
    (b'+', [0b00000, 0b00100, 0b00100, 0b11111, 0b00100, 0b00100, 0b00000]),
    (b'*', [0b00000, 0b10101, 0b01110, 0b11111, 0b01110, 0b10101, 0b00000]),
];

/// The 3x5 face, for labels below what the large one can fit.
///
/// It carries no punctuation the large face has and it never will: at three
/// pixels wide a comma and a full stop are the same pixel, and an apostrophe
/// and a colon differ by one. A face that cannot tell its characters apart is
/// worse than one that admits it does not have them.
#[rustfmt::skip]
const TINY_FONT: [(u8, [u8; TINY_GLYPH_HEIGHT]); 44] = [
    (b'A', [0b010, 0b101, 0b111, 0b101, 0b101]),
    (b'B', [0b110, 0b101, 0b110, 0b101, 0b110]),
    (b'C', [0b011, 0b100, 0b100, 0b100, 0b011]),
    (b'D', [0b110, 0b101, 0b101, 0b101, 0b110]),
    (b'E', [0b111, 0b100, 0b110, 0b100, 0b111]),
    (b'F', [0b111, 0b100, 0b110, 0b100, 0b100]),
    (b'G', [0b011, 0b100, 0b101, 0b101, 0b011]),
    (b'H', [0b101, 0b101, 0b111, 0b101, 0b101]),
    (b'I', [0b111, 0b010, 0b010, 0b010, 0b111]),
    (b'J', [0b001, 0b001, 0b001, 0b101, 0b010]),
    (b'K', [0b101, 0b101, 0b110, 0b101, 0b101]),
    (b'L', [0b100, 0b100, 0b100, 0b100, 0b111]),
    (b'M', [0b101, 0b111, 0b111, 0b101, 0b101]),
    (b'N', [0b101, 0b111, 0b111, 0b111, 0b101]),
    (b'O', [0b010, 0b101, 0b101, 0b101, 0b010]),
    (b'P', [0b110, 0b101, 0b110, 0b100, 0b100]),
    (b'Q', [0b010, 0b101, 0b101, 0b111, 0b011]),
    (b'R', [0b110, 0b101, 0b110, 0b101, 0b101]),
    (b'S', [0b011, 0b100, 0b010, 0b001, 0b110]),
    (b'T', [0b111, 0b010, 0b010, 0b010, 0b010]),
    (b'U', [0b101, 0b101, 0b101, 0b101, 0b011]),
    (b'V', [0b101, 0b101, 0b101, 0b101, 0b010]),
    (b'W', [0b101, 0b101, 0b111, 0b111, 0b101]),
    (b'X', [0b101, 0b101, 0b010, 0b101, 0b101]),
    (b'Y', [0b101, 0b101, 0b010, 0b010, 0b010]),
    (b'Z', [0b111, 0b001, 0b010, 0b100, 0b111]),
    (b'0', [0b111, 0b101, 0b101, 0b101, 0b111]),
    (b'1', [0b010, 0b110, 0b010, 0b010, 0b111]),
    (b'2', [0b110, 0b001, 0b010, 0b100, 0b111]),
    (b'3', [0b110, 0b001, 0b010, 0b001, 0b110]),
    (b'4', [0b101, 0b101, 0b111, 0b001, 0b001]),
    (b'5', [0b111, 0b100, 0b110, 0b001, 0b110]),
    (b'6', [0b011, 0b100, 0b110, 0b101, 0b010]),
    (b'7', [0b111, 0b001, 0b010, 0b010, 0b010]),
    (b'8', [0b010, 0b101, 0b010, 0b101, 0b010]),
    (b'9', [0b010, 0b101, 0b011, 0b001, 0b110]),
    (b' ', [0b000, 0b000, 0b000, 0b000, 0b000]),
    (b'-', [0b000, 0b000, 0b111, 0b000, 0b000]),
    (b'.', [0b000, 0b000, 0b000, 0b000, 0b010]),
    (b':', [0b000, 0b010, 0b000, 0b010, 0b000]),
    (b'/', [0b001, 0b001, 0b010, 0b100, 0b100]),
    (b'+', [0b000, 0b010, 0b111, 0b010, 0b000]),
    (b'!', [0b010, 0b010, 0b010, 0b000, 0b010]),
    (b'?', [0b110, 0b001, 0b010, 0b000, 0b010]),
];

#[cfg(test)]
mod tests {
    use super::*;

    /// Render a glyph back into the string form the tables were written from.
    fn picture(rows: &[u8], width: usize) -> alloc::vec::Vec<alloc::string::String> {
        rows.iter()
            .map(|row| {
                (0..width)
                    .map(|col| if lit(*row, col, width) { '#' } else { '.' })
                    .collect()
            })
            .collect()
    }

    #[test]
    fn a_row_literal_reads_left_to_right() {
        // The whole table is unreviewable if this is backwards: every glyph
        // would still be a valid glyph, just mirrored.
        let rows = glyph(b'F').expect("F is in the ROM");
        assert_eq!(
            picture(rows, GLYPH_WIDTH),
            ["#####", "#....", "####.", "#....", "#....", "#....", "#...."]
        );
    }

    #[test]
    fn lower_case_folds_up() {
        assert_eq!(glyph(b'a'), glyph(b'A'));
        assert_eq!(tiny_glyph(b'z'), tiny_glyph(b'Z'));
    }

    #[test]
    fn an_unsupported_character_has_no_glyph() {
        assert!(glyph(b'~').is_none());
        assert!(glyph(0x00).is_none());
        // The small face genuinely has less of the charset, and callers have
        // to cope rather than assume the two are interchangeable.
        assert!(glyph(b'(').is_some());
        assert!(tiny_glyph(b'(').is_none());
    }

    #[test]
    fn every_glyph_fits_its_cell() {
        // A row with a bit above the glyph width would bleed into the
        // neighbouring character, and only for that one character.
        for (ch, rows) in FONT {
            for row in rows {
                assert!(row < (1 << GLYPH_WIDTH), "{} overflows its cell", ch as char);
            }
        }

        for (ch, rows) in TINY_FONT {
            for row in rows {
                assert!(row < (1 << TINY_GLYPH_WIDTH), "{} overflows its cell", ch as char);
            }
        }
    }

    #[test]
    fn no_character_is_in_a_face_twice() {
        // A duplicate is invisible: the first entry wins and the second is
        // dead art nobody notices is unused.
        for (index, (ch, _)) in FONT.iter().enumerate() {
            assert!(
                !FONT[index + 1..].iter().any(|(other, _)| other == ch),
                "{} appears twice in the large face",
                *ch as char
            );
        }

        for (index, (ch, _)) in TINY_FONT.iter().enumerate() {
            assert!(
                !TINY_FONT[index + 1..].iter().any(|(other, _)| other == ch),
                "{} appears twice in the small face",
                *ch as char
            );
        }
    }

    #[test]
    fn space_is_blank_and_everything_else_is_not() {
        assert!(glyph(b' ').expect("space is in the ROM").iter().all(|row| *row == 0));
        assert!(tiny_glyph(b' ').expect("space is in the ROM").iter().all(|row| *row == 0));

        for (ch, rows) in FONT {
            if ch != b' ' {
                assert!(rows.iter().any(|row| *row != 0), "{} is blank", ch as char);
            }
        }

        for (ch, rows) in TINY_FONT {
            if ch != b' ' {
                assert!(rows.iter().any(|row| *row != 0), "{} is blank", ch as char);
            }
        }
    }

    #[test]
    fn the_faces_agree_on_the_characters_they_share() {
        // Not pixel for pixel — they cannot be. But a character present in one
        // and absent from the other is how a label silently loses a hyphen.
        for (ch, _) in TINY_FONT {
            assert!(glyph(ch).is_some(), "{} is only in the small face", ch as char);
        }
    }
}
