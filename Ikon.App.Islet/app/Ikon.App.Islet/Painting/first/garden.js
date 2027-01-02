const thing = { name: "Pumpkin Patch", width: 68, height: 46, lives: "land" };
function paint(t) {
  const dark = "wood.4";
  function leaf(x,y,d,s) {
    poly([[x,y],[x+d*2,y-s+1],[x+d*5,y-s],[x+d*4,y-2]],"pine.3");
    poly([[x,y],[x+d*2,y-s+1],[x+d*5,y-s]],"leaf.1");
    line(x,y,x+d*3,y-s+2,"leaf.3",1);
  }
  function cabbage(x,y) {
    ball(x,y,6,4,"pine");
    ball(x-3,y-1,3,3,"leaf");
    ball(x+3,y-2,3,3,"leaf");
    ball(x,y-3,4,3,"leaf");
    poly([[x-5,y-1],[x-1,y],[x+2,y+3],[x-3,y+2]],"leaf.2");
    line(x-4,y-1,x,y+2,"leaf.0",1);
    line(x+1,y+2,x+4,y-1,"pine.1",1);
    pixel(x-1,y-4,"leaf.0");
  }
  function pumpkin(x,y,r) {
    ellipse(x+1,y+3,r+1,3,"wood.4");
    ellipse(x,y,r,r-1,"brick.3");
    for(let i=-2;i<=2;i++) {
      let dx=Math.round(i*r*.32);
      let h=r-1-Math.abs(i);
      ellipse(x+dx,y,Math.ceil(r*.34),h,"brick.2");
      ellipse(x+dx-1,y-1,Math.max(1,Math.floor(r*.28)),h-1,"gold.2");
      line(x+dx-1,y-h+1,x+dx-2,y-1,i<1?"gold.0":"gold.1",1);
    }
    line(x,y-r+2,x-1,y-r-1,"pine.4",2);
    line(x-1,y-r-1,x+1,y-r-2,"wood.2",1);
    leaf(x,y-r+2,1,4);
  }
  // The old paling fence
  for(let y of [19,24]) {
    rect(5,y,55,3,dark);
    rect(5,y,55,1,"wood.1");
  }
  for(let i=0;i<8;i++) {
    let x=7+i*7, y=14+(i*5%4);
    poly([[x,28],[x,y+2],[x+2,y],[x+4,y+2],[x+4,28]],"wood.2");
    line(x,y+2,x,27,"wood.0",1);
    line(x+4,y+2,x+4,27,dark,1);
    pixel(x+2,20,"stone.3");
    pixel(x+2,25,"stone.3");
  }
  // Raised bed and furrows
  poly([[8,24],[59,24],[65,40],[63,44],[4,44],[2,40]],"wood.4");
  poly([[9,24],[58,24],[63,40],[4,40]],"wood.3");
  for(let y of [28,33,38]) {
    line(9,y,59,y,"wood.2",2);
    line(8,y+1,60,y+1,"wood.4",1);
  }
  speckle(9,25,49,14,"sand.2",32,19);
  line(3,40,8,25,"wood.1",2);
  line(64,40,59,25,"wood.2",2);
  block(3,40,62,5,"wood");
  rect(4,40,60,1,"wood.0");
  line(12,43,23,43,"wood.3",1);
  line(41,42,54,42,"wood.3",1);
  for(let x of [5,30,61]) {
    rect(x,39,3,6,"wood.3");
    rect(x,39,2,5,"wood.1");
    pixel(x+1,41,"ink.3");
  }
  // Straw sentinel
  block(41,12,3,21,"wood");
  line(29,15,56,12,dark,2);
  for(let i=0;i<4;i++) {
    line(31,15,26+i%2,13+i,"gold.1",1);
    line(54,13,58-i%2,10+i,"gold.1",1);
    line(39+i*2,22,38+i*2,26-i%2,"gold.2",1);
  }
  poly([[31,13],[39,12],[44,11],[54,10],[55,15],[47,16],[48,24],[43,23],[40,25],[36,23],[38,17],[31,18]],"sea.3");
  poly([[31,13],[40,12],[44,12],[53,10],[54,12],[45,14],[44,21],[38,22],[39,15],[31,16]],"sea.1");
  line(32,13,32,17,"sea.4",1);
  line(53,11,54,15,"sea.4",1);
  rect(44,18,3,3,"brick.2");
  pixel(44,18,"sand.0");
  for(let y of [16,19,22]) pixel(41,y,"gold.0");
  ball(41,9,6,5,"sand");
  rect(38,8,2,2,"ink.4");
  rect(44,8,1,2,"ink.4");
  pixel(41,10,"brick.1");
  line(39,11,43,12,"wood.4",1);
  pixel(40,12,dark);
  pixel(43,11,dark);
  line(37,13,45,14,"brick.3",2);
  line(37,13,44,13,"brick.1",1);
  let f=Math.round(wave(t,1.5,0));
  poly([[44,13],[48,14],[52,16+f],[49,16+f],[48,18+f],[44,15]],"brick.2");
  poly([[35,6],[36,2],[42,1],[46,5],[46,7]],"gold.2");
  line(37,2,41,2,"sand.0",1);
  line(36,5,46,4,"wood.3",2);
  line(32,7,49,5,"wood.4",2);
  line(32,6,49,4,"gold.1",1);
  // Greens and trailing squash vines
  cabbage(14,26);
  cabbage(26,26);
  cabbage(55,27);
  for(let x of [10,21,32,49,59]) {
    line(x,36,x+2,30,"pine.3",1);
    leaf(x+1,33,-1,5);
    leaf(x+1,32,1,5);
  }
  pumpkin(33,33,5);
  pumpkin(14,35,6);
  pumpkin(49,35,7);
  pumpkin(24,37,5);
  leaf(39,39,-1,4);
  leaf(39,39,1,5);
  line(55,38,58,41,"pine.3",1);
  leaf(58,42,1,4);
  outline("ink.4");
}
