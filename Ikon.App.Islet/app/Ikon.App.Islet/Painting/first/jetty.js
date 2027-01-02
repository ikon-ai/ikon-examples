const thing = { name: "Fishing Jetty", width: 64, height: 42, lives: "water" };
function paint(t) {
  function piling(x, y, h) {
    tube(x - 3, y, 7, h, "wood");
    rect(x - 3, y + h - 4, 7, 3, "pine.4");
    rect(x - 2, y + h - 4, 2, 2, "pine.2");
    ellipse(x, y, 3, 2, "wood.1");
    ellipse(x, y, 2, 1, "sand.2");
    pixel(x, y, "wood.3");
  }

  piling(15, 19, 16);
  piling(49, 18, 17);
  line(9, 37, 27, 26, "wood.4", 3);
  line(27, 27, 43, 38, "wood.3", 3);
  line(10, 36, 25, 27, "wood.2", 1);
  block(4, 27, 43, 5, "wood");
  poly([[47,27],[54,21],[54,26],[47,32]], "wood.4");
  rect(5, 30, 41, 2, "wood.3");
  rect(6, 28, 39, 1, "wood.1");

  poly([[3,27],[12,20],[54,20],[46,28]], "wood.4");
  for (let i = 0; i < 8; i++) {
    let x = 3 + 5 * i;
    let k = [0,1,0,0,-1,0,1,0][i];
    let c = [1,2,1,2,2,1,2,1][i];
    poly([[x,27+k],[x+9,20],[x+13,20],[x+4,27+k]], "wood." + c);
    line(x,27+k,x+9,20,"sand.2",1);
    line(x+1,27+k,x+4,27+k,"wood.0",1);
    pixel(x+3,26+k,"wood.4");
    pixel(x+10,21,"wood.3");
  }
  line(16,25,20,22,"wood.3",1);
  line(29,25,32,23,"wood.0",1);
  line(38,24,41,22,"wood.3",1);

  piling(7, 26, 15);
  piling(44, 26, 15);
  for (let x of [7,44]) {
    rect(x-3,29,7,3,"sand.3");
    line(x-3,29,x+3,30,"sand.1",1);
    line(x-3,31,x+3,32,"sand.2",1);
    pixel(x+2,35,"wood.4");
  }
  line(5,36,5,38,"pine.2",1);
  pixel(43,37,"leaf.2");

  tube(11, 4, 5, 19, "wood");
  line(12,5,12,19,"wood.0",1);
  line(14,11,21,4,"wood.3",2);
  line(14,10,20,4,"wood.1",1);
  rect(10,3,17,3,"wood.3");
  rect(10,3,17,1,"wood.0");
  rect(11,2,5,2,"wood.2");
  pixel(13,4,"ink.3");
  rect(10,18,7,2,"sand.2");
  line(10,18,16,19,"sand.0",1);
  line(23,5,23,8,"ink.3",1);
  line(22,7,24,7,"ink.3",1);
  poly([[19,11],[22,8],[24,8],[27,11]],"ink.3");
  rect(20,11,7,7,"ink.4");
  rect(21,11,5,6,"lamp");
  rect(22,12,1,4,"gold.0");
  rect(25,12,1,5,"gold.2");
  rect(19,10,9,1,"ink.2");
  rect(20,17,7,2,"ink.3");
  rect(21,17,5,1,"gold.3");
  pixel(21,9,"stone.1");

  line(26,22,26,18,"stone.3",1);
  line(26,18,31,17,"stone.2",1);
  line(31,17,33,22,"stone.3",1);
  poly([[25,21],[34,21],[33,26],[26,26]],"sea.3");
  rect(27,22,2,4,"sea.1");
  ellipse(29,21,4,1,"stone.1");
  ellipse(29,21,3,1,"ink.3");
  pixel(30,21,"sea.1");

  let bob = Math.round(wave(t,1,0));
  line(56,9,59,32+bob,"stone.1",1);
  line(32,27,40,16,"wood.4",3);
  line(33,26,41,15,"wood.1",1);
  line(39,17,48,8,"ink.3",2);
  line(48,8,53,6,"ink.3",1);
  line(53,6,56,9,"ink.3",1);
  line(40,16,48,8,"gold.2",1);
  pixel(44,12,"brick.2");
  pixel(50,7,"brick.2");
  pixel(56,9,"gold.1");
  ball(39,21,3,3,"stone");
  ellipse(39,21,2,2,"ink.3");
  pixel(38,20,"stone.0");
  line(39,21,41,23,"gold.2",1);
  pixel(42,23,"ink.4");
  line(59,30+bob,59,35+bob,"ink.3",1);
  ellipse(59,33+bob,2,2,"white.1");
  rect(57,32+bob,5,2,"brick.1");
  pixel(58,32+bob,"brick.0");
  pixel(59,30+bob,"gold.1");

  texture("wood",0.16,37);
  outline("ink.4");
}
