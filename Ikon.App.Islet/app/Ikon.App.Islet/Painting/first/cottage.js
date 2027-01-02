const thing = { name: "Rose Cottage", width: 58, height: 55, lives: "land" };
function paint(t) {
  for (let i = 5; i >= 0; i--) {
    let u = (i + t) / 6;
    let x = Math.round(43 - 10 * u + wave(t, 1.5, i / 7));
    let y = Math.round(10 - 8 * u);
    let r = i > 3 ? 1 : 2;
    ellipse(x, y, r + 1, r, i > 3 ? "white.1" : "stone.1");
    ellipse(x - 1, y - 1, r, 1, "white.0");
  }

  block(39, 9, 8, 15, "brick");
  rect(44, 11, 3, 11, "brick.3");
  rect(38, 8, 10, 3, "brick.3");
  rect(38, 8, 9, 1, "brick.0");
  rect(40, 7, 6, 1, "ink.3");
  rect(40, 13, 3, 1, "brick.0");
  rect(43, 16, 3, 1, "brick.1");

  block(6, 28, 46, 23, "sand");
  rect(32, 29, 20, 21, "sand.2");
  poly([[6, 30], [19, 13], [33, 30]], "sand.0");
  rect(7, 29, 24, 20, "sand.0");
  rect(6, 48, 46, 4, "stone.3");
  for (let x = 7; x < 51; x += 5) {
    rect(x, 49, 4, 2, x % 2 ? "stone.1" : "stone.2");
  }
  rect(32, 30, 20, 3, "wood.4");
  rect(50, 31, 2, 18, "wood.3");
  rect(30, 28, 3, 21, "wood.3");
  rect(6, 28, 2, 21, "wood.2");

  slope([[18, 12], [39, 14], [55, 30], [33, 31]], "brick");
  for (let j = 0; j < 5; j++) {
    let y = 15 + 3 * j;
    let a = 21 + 3 * j;
    let b = 39 + 3 * j;
    line(a, y, b, y + 1, "brick.3", 1);
    for (let x = a + (j % 2) * 2; x < b; x += 5) {
      line(x, y, x + 2, y + 2, "brick.1", 1);
      pixel(x + 3, y + 2, "brick.4");
    }
  }
  line(19, 12, 39, 14, "brick.1", 3);
  line(20, 11, 39, 13, "brick.0", 1);
  line(33, 30, 54, 30, "wood.4", 3);
  line(34, 29, 54, 29, "brick.1", 1);
  line(3, 31, 19, 12, "wood.4", 5);
  line(19, 12, 34, 31, "wood.4", 5);
  line(3, 29, 19, 11, "brick.1", 3);
  line(19, 11, 35, 29, "brick.2", 3);
  line(3, 28, 19, 10, "brick.0", 1);
  line(19, 10, 35, 28, "brick.1", 1);
  line(7, 30, 31, 30, "wood.2", 2);

  ball(19, 24, 4, 4, "wood");
  ellipse(19, 24, 3, 3, "ink.3");
  ellipse(19, 24, 2, 2, "lamp");
  rect(19, 22, 1, 5, "wood.3");
  rect(17, 24, 5, 1, "wood.3");

  ellipse(19, 38, 6, 6, "wood.4");
  rect(13, 38, 13, 14, "wood.4");
  ellipse(19, 38, 4, 4, "pine.2");
  rect(15, 38, 9, 13, "pine.2");
  for (let x = 16; x < 24; x += 3) rect(x, 39, 1, 12, "pine.3");
  ellipse(19, 37, 3, 2, "lamp");
  rect(19, 35, 1, 5, "wood.3");
  rect(16, 38, 7, 1, "wood.3");
  rect(15, 48, 9, 1, "pine.4");
  pixel(22, 44, "gold.0");
  pixel(22, 45, "gold.3");
  block(12, 51, 15, 3, "stone");
  rect(11, 53, 17, 2, "stone.2");
  rect(11, 53, 16, 1, "stone.0");

  rect(36, 34, 13, 11, "wood.4");
  rect(37, 35, 11, 9, "lamp");
  rect(42, 35, 1, 9, "wood.3");
  rect(37, 39, 11, 1, "wood.3");
  rect(34, 34, 2, 11, "pine.2");
  rect(49, 34, 2, 11, "pine.3");
  rect(35, 45, 15, 2, "wood.2");
  rect(36, 47, 13, 1, "wood.4");

  function rose(x, y, c) {
    ellipse(x, y, 2, 2, c + ".3");
    rect(x - 1, y - 2, 2, 2, c + ".0");
    rect(x - 2, y, 2, 1, c + ".1");
    pixel(x + 1, y - 1, c + ".1");
    pixel(x, y, c + ".2");
    pixel(x, y + 1, c + ".1");
  }
  function vine(p) {
    for (let i = 1; i < p.length; i++) {
      let [x, y] = p[i], [a, b] = p[i - 1];
      line(a, b, x, y, "pine.3", 2);
      ball(x - 1, y + 1, 2, 1, "leaf");
      ball(x + 2, y - 1, 2, 1, "leaf");
    }
  }
  vine([[5, 51], [7, 47], [6, 43], [10, 39], [9, 35], [7, 31], [11, 27], [13, 23]]);
  vine([[30, 51], [32, 47], [29, 43], [31, 39], [29, 35], [31, 31], [27, 28]]);
  for (let x = 36; x <= 49; x += 3) ball(x, 44, 2, 1, "leaf");
  for (let p of [[6, 46], [10, 41], [7, 35], [11, 30], [13, 24], [30, 46], [30, 37], [28, 30], [39, 44], [46, 43]]) rose(p[0], p[1], "brick");
  for (let p of [[9, 49], [6, 39], [9, 28], [32, 41], [28, 34], [43, 44]]) rose(p[0], p[1], "plum");
  for (let x of [4, 8, 29, 33, 49, 52]) ball(x, 51, 3, 2, "leaf");
  outline("ink.4");
}
