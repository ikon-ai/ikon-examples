const thing = { name: "Spouting Whale", width: 82, height: 49, lives: "swims" };
function paint(t) {
  const b = Math.round(wave(t, 2, 0.25));
  const f = Math.round(wave(t, 3, 0.06));
  const y = n => n + b;
  const p = (points, c) => poly(points.map(([x,h]) => [x,y(h)]), c);

  // The two lobes of the lifted tail
  poly([[19,y(31)],[13,24+f],[7,22+f],[3,18+f],[2,13+f],
        [8,14+f],[13,16+f],[16,19+f],[18,13+f],[23,10+f],
        [28,10+f],[26,15+f],[22,20+f],[19,22+f],[24,y(30)]], "sea.3");
  poly([[3,14+f],[9,15+f],[15,20+f],[11,20+f],[6,18+f]], "sea.1");
  poly([[17,20+f],[19,14+f],[23,11+f],[27,11+f],[23,14+f]], "sea.1");
  line(15,20+f,18,y(28),"sea.2",2);

  // Rising back and broad, blunt head
  p([[14,23+f-b],[19,21+f-b],[23,25],[29,26],[37,23],
     [46,20],[55,18],[65,18],[72,20],[77,24],[79,29],
     [79,35],[76,39],[69,42],[57,44],[43,43],[33,39],
     [26,34],[20,32],[16,28]], "sea.3");
  p([[16,23+f-b],[20,23+f-b],[24,27],[30,27],[38,23],
     [48,20],[56,18],[65,18],[72,20],[76,24],[77,28],
     [70,27],[59,28],[47,31],[37,34],[28,32],[21,29]], "sea.2");
  p([[27,27],[35,24],[39,19],[42,19],[42,23],[48,21],
     [55,19],[66,19],[71,21],[58,21],[48,23],[37,27],[30,29]], "sea.1");
  line(49,y(21),56,y(19),"sea.0",1);
  line(59,y(19),65,y(19),"sea.0",1);
  pixel(68,y(20),"sea.0");
  p([[20,30],[29,33],[39,34],[52,32],[67,30],[78,30],
     [78,36],[73,40],[63,43],[47,43],[35,40],[27,35]], "sea.4");

  // Creamy throat and its curved baleen folds
  p([[35,37],[45,37],[54,35],[62,34],[70,35],[78,32],
     [78,36],[75,39],[68,42],[57,44],[46,43],[39,41]], "white.2");
  p([[48,37],[59,35],[69,36],[77,34],[75,38],[68,40],
     [58,42],[50,41]], "white.1");
  for (let i=0;i<5;i++) {
    let x=52+i*5;
    let h=43-Math.floor(i*i/4);
    line(x,y(36),x-1,y(h-2),"stone.2",1);
    line(x-1,y(h-2),x-3,y(h),"stone.2",1);
  }
  p([[57,33],[62,33],[68,34],[74,33],[79,30],[79,32],
     [75,35],[68,36],[62,35],[58,35]], "ink.4");
  line(57,y(34),59,y(32),"ink.4",1);
  pixel(60,y(32),"sea.1");

  // Eye, brow and little barnacle-like markings
  ellipse(57,y(29),3,3,"sea.3");
  ellipse(57,y(28),2,2,"ink.4");
  pixel(56,y(27),"white.0");
  line(54,y(24),57,y(23),"sea.4",1);
  for (const [x,h] of [[31,30],[34,29],[37,31],[40,28],[44,29],[46,26],[49,27],[72,25],[74,27]]) {
    pixel(x,y(h),"sea.0");
  }

  // Near flipper
  p([[44,32],[50,34],[48,39],[43,43],[35,45],[30,44],
     [34,41],[37,36]], "ink.3");
  p([[43,32],[48,34],[44,38],[38,42],[32,44],[37,37]], "sea.3");
  line(38,y(36),43,y(33),"sea.1",1);
  line(34,y(42),39,y(39),"sea.2",1);

  // Blowhole and a pulsing double plume
  ellipse(53,y(19),4,1,"sea.4");
  ellipse(53,y(18),2,1,"ink.4");
  const lift = (1-Math.cos(t*2*Math.PI))/2;
  const base = y(18);
  const rise = Math.round(4+11*lift);
  const top = base-rise;
  const spread = Math.round(3+6*lift);
  poly([[51,base],[52,base-5],[51,top+3],[48,top+1],
        [52,top+1],[54,top+5],[55,base-4],[55,base]],"sea.0");
  line(53,base-1,53,top+3,"white.0",2);
  for (const d of [-1,1]) {
    const x = 53+d*spread;
    const h = top+(d===1?1:0);
    line(53,top+5,53+d*3,h+1,"white.0",2);
    line(53+d*3,h+1,x,h+2,"sea.0",2);
    line(53+d*3,h,x-d,h+1,"white.0",1);
    line(x,h+2,x+d,h+4,"sea.0",1);
    if (lift>0.2) {
      ellipse(x+d*2,h+6,1,1,"white.0");
      pixel(x+d*4,h+4,"sea.0");
      pixel(x-d*3,h+5,"white.0");
    }
  }

  // Churn along the waterline
  const w = Math.round(wave(t,2,0));
  for (const [x,h,r] of [[14,43,7],[26,46,9],[42,47,12],[58,46,10],[72,44,7]]) {
    ellipse(x+w,h,r,1,"sea.1");
    line(x-r+2+w,h-1,x+2+w,h-1,"white.0",1);
  }
  for (const [x,h] of [[9,40],[16,41],[23,43],[66,43],[76,41]]) {
    pixel(x-w,h,"white.0");
    pixel(x-w+1,h+1,"sea.0");
  }
  outline("ink.4");
}
