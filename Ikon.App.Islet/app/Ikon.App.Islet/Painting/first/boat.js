const thing = { name: "Scarlet Sailboat", width: 44, height: 44, lives: "water" };
function paint(t) {
  const flutter = Math.round(wave(t, 1, 0));
  const tip = Math.round(wave(t, 1, 0.23));

  // Rudder and tiller
  poly([[4,34],[7,35],[6,41],[3,40]], "wood.3");
  line(5,35,11,32,"wood.2",1);

  // Standing rigging
  line(24,5,41,32,"wood.4",1);
  line(23,6,3,32,"wood.3",1);

  // Mast and little brass truck
  rect(23,3,2,32,"wood.3");
  rect(23,3,1,30,"wood.1");
  ball(24,2,1,1,"gold");

  // Swallow-tailed pennant
  poly([[22,3],[18,3+flutter],[12,2+tip],[15,5+tip],
        [12,7+tip],[18,6+flutter],[22,6]],"gold.2");
  line(17,3+flutter,22,3,"gold.0",1);

  // Cream headsail
  poly([[26,9],[29,15],[33,21],[39,29],[26,30]],"sand.3");
  poly([[26,9],[29,16],[33,22],[38,28],[27,28]],"white.1");
  poly([[26,10],[28,17],[29,24],[27,28]],"white.0");
  line(28,22,33,22,"sand.1",1);
  line(27,29,38,28,"sand.2",1);

  // Broad, wind-filled red mainsail
  poly([[21,6],[21,29],[15,29],[8,28],[2,26],
        [5,20],[10,14],[16,9]],"brick.4");
  poly([[21,6],[20,28],[14,28],[8,27],[2,25],
        [5,20],[10,14],[16,9]],"brick.2");
  poly([[20,7],[16,10],[11,15],[7,21],[5,25],
        [2,25],[5,20],[10,14],[16,9]],"brick.1");
  poly([[20,8],[20,28],[15,28],[17,23],[19,15]],"brick.3");
  line(5,20,11,21,"brick.3",1);
  line(12,21,19,21,"brick.3",1);
  line(10,14,15,15,"brick.3",1);
  line(16,15,20,15,"brick.3",1);
  line(6,19,10,15,"brick.0",1);
  line(3,25,8,27,"brick.1",1);
  for (let y of [8,15,22,28]) {
    line(21,y,23,y,"sand.2",1);
  }

  // Boom and sheets
  line(2,27,23,30,"wood.4",2);
  line(3,27,22,29,"wood.1",1);
  line(4,28,9,33,"sand.3",1);
  line(38,29,41,32,"sand.3",1);

  // Recessed deck
  poly([[3,32],[12,31],[29,31],[41,30],[37,35],
        [11,36]],"wood.4");
  poly([[6,32],[15,32],[34,32],[37,31],[34,34],
        [12,35]],"wood.2");
  rect(22,30,4,4,"wood.3");
  rect(22,30,4,1,"gold.2");
  rect(9,30,2,4,"wood.3");
  rect(8,30,4,1,"wood.1");

  // Sweeping clinker hull
  poly([[2,32],[10,34],[24,35],[34,33],[42,30],
        [39,36],[35,40],[29,42],[12,42],[7,39]],"wood.4");
  poly([[4,33],[13,35],[25,35],[35,33],[41,31],
        [38,36],[33,39],[13,40],[8,38]],"wood.2");
  poly([[7,37],[15,38],[28,38],[37,35],[34,39],
        [29,42],[12,42]],"sea.4");
  line(12,41,29,41,"sea.3",1);
  line(8,36,16,37,"gold.2",1);
  line(16,37,27,37,"gold.2",1);
  line(27,37,37,34,"gold.2",1);
  line(2,32,12,34,"sand.0",1);
  line(12,34,25,34,"sand.1",1);
  line(25,34,34,32,"sand.1",1);
  line(34,32,42,30,"sand.0",1);

  // Life ring hanging over the rail
  ellipse(14,35,3,3,"brick.4");
  ellipse(14,35,3,2,"brick.1");
  rect(13,33,2,1,"white.0");
  rect(13,37,2,1,"white.1");
  rect(11,35,1,1,"white.0");
  rect(17,35,1,1,"white.1");
  ellipse(14,35,1,1,"wood.4");
  pixel(35,35,"gold.0");
  pixel(30,36,"gold.0");

  outline("ink.4");
}
