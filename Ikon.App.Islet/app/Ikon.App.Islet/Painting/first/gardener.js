const thing = { name: "Old Gardener", width: 27, height: 21, lives: "walks" };
function paint(t) {
  const stride = Math.round(wave(t, 3, 0));
  const bob = -Math.round(Math.abs(wave(t, 1, 0)));
  const swing = Math.round(wave(t, 1, 0.5));
  function boot(x, y, shade) {
    rect(x - 1, y - 3, 3, 4, shade);
    rect(x, y - 1, 4, 2, shade);
    rect(x - 1, y, 5, 1, "ink.4");
    pixel(x + 2, y - 1, "wood.2");
  }
  function leg(x, d, lift, far) {
    const y = 20 - lift;
    line(x, 13 + bob, x + d, y - 3, far ? "ink.3" : "sea.4", 3);
    boot(x + d, y, far ? "wood.4" : "wood.3");
  }
  leg(10, -stride, Math.max(0, Math.round(wave(t, 2, 0.25))), true);
  leg(8, stride, Math.max(0, Math.round(wave(t, 2, 0.75))), false);

  const y = bob;
  line(12, 9 + y, 16 + swing, 12 + y, "leaf.4", 3);
  poly([[7, 8+y], [12, 8+y], [14, 12+y], [13, 15+y],
        [5, 15+y], [5, 11+y]], "pine.4");
  ball(9, 11+y, 4, 4, "leaf");
  rect(6, 14+y, 7, 2, "pine.3");
  poly([[10, 9+y], [13, 10+y], [14, 15+y], [9, 15+y]], "sea.3");
  line(8, 9+y, 11, 12+y, "sea.1", 1);
  pixel(11, 12+y, "gold.1");
  rect(10, 13+y, 3, 2, "sea.4");
  pixel(11, 13+y, "sea.2");

  ball(11, 7+y, 4, 3, "peach");
  ellipse(8, 7+y, 2, 2, "white.2");
  pixel(7, 6+y, "white.0");
  rect(13, 7+y, 3, 2, "peach.2");
  pixel(15, 7+y, "peach.1");
  pixel(13, 6+y, "ink.4");
  rect(12, 5+y, 2, 1, "white.1");
  poly([[9, 7+y], [11, 9+y], [14, 9+y], [13, 12+y],
        [10, 11+y], [9, 9+y]], "white.2");
  rect(11, 8+y, 4, 1, "white.0");
  pixel(12, 9+y, "wood.4");
  pixel(11, 10+y, "white.0");
  pixel(9, 7+y, "peach.2");

  ball(9, 4+y, 5, 3, "sand");
  rect(5, 3+y, 9, 2, "wood.3");
  rect(6, 3+y, 5, 1, "brick.2");
  ellipse(9, 5+y, 8, 1, "gold.3");
  line(2, 4+y, 8, 4+y, "sand.0", 1);
  rect(8, 4+y, 8, 1, "sand.1");
  pixel(4, 5+y, "sand.1");
  pixel(7, 2+y, "sand.0");
  pixel(11, 2+y, "gold.2");
  pixel(5, 3+y, "leaf.2");

  const cx = 17 + swing, cy = 14 + y;
  line(cx-2, cy+1, cx-2, cy-2, "sea.4", 1);
  line(cx-2, cy-2, cx+1, cy-3, "sea.2", 1);
  line(cx+1, cy-3, cx+3, cy, "sea.3", 1);
  poly([[cx+2, cy+1], [cx+6, cy-2], [cx+7, cy-1],
        [cx+3, cy+3]], "sea.3");
  line(cx+3, cy+1, cx+6, cy-2, "sea.1", 1);
  line(cx+6, cy-3, cx+7, cy-1, "stone.2", 2);
  tube(cx-3, cy, 7, 5, "sea");
  rect(cx-3, cy, 7, 1, "sea.1");
  rect(cx-2, cy+4, 5, 1, "sea.4");
  pixel(cx-2, cy+1, "white.1");

  line(7, 10+y, 10, 13+y, "leaf.4", 3);
  line(7, 10+y, 10, 12+y, "leaf.1", 2);
  line(10, 13+y, cx-2, cy-2, "peach.2", 2);
  rect(10, 12+y, 2, 2, "sand.1");
  rect(cx-2, cy-3, 3, 2, "peach.1");
  pixel(cx, cy-2, "peach.3");
  outline("ink.4");
}
