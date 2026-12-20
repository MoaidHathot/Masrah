'use strict';
// Retain a two-by-two texel tile per cell. Only changed tiles cross the WASM boundary.
// One nearest-neighbour draw scales every quadrant; other glyphs stay on the text canvas.
window.blockLayer = (canvas, columns, maxRows, lost) => {
  const gl = canvas.getContext('webgl2', {alpha:true, antialias:false, depth:false});
  if (!gl) return null;
  const program = gl.createProgram();
  const shader = (type, code) => {
    const part = gl.createShader(type);
    gl.shaderSource(part, code);
    gl.compileShader(part);
    gl.attachShader(program, part);
    gl.deleteShader(part);
  };
  shader(gl.VERTEX_SHADER, `#version 300 es
    out vec2 uv;
    void main() {
      vec2 corner = vec2(gl_VertexID == 1 ? 2. : 0., gl_VertexID == 2 ? 2. : 0.);
      uv = vec2(corner.x,1.-corner.y);
      gl_Position = vec4(2.*corner-1.,0.,1.);
    }`);
  shader(gl.FRAGMENT_SHADER, `#version 300 es
    precision highp float;
    in vec2 uv;
    uniform sampler2D image;
    uniform float fraction;
    out vec4 pixel;
    void main() { pixel = texture(image, vec2(uv.x,uv.y*fraction)); }`);
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program,gl.LINK_STATUS)) return null;
  gl.useProgram(program);
  const fraction = gl.getUniformLocation(program,'fraction');
  gl.bindTexture(gl.TEXTURE_2D,gl.createTexture());
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
  gl.texStorage2D(gl.TEXTURE_2D,1,gl.RGBA8,columns*2,maxRows*2);
  const rgba = new Uint8Array(columns*maxRows*16);
  canvas.addEventListener('webglcontextlost',lost);
  return {
    clear() { rgba.fill(0); },
    tile(data,i,mask) {
      const offset = 8*(data[i]+data[i+1]*columns*2);
      for(let k=0;k<4;k++) {
        const pixel=offset+4*(k%2)+(k>=2?columns*8:0);
        const color=i+((mask&(1<<k))?5:2);
        rgba[pixel]=data[color]; rgba[pixel+1]=data[color+1]; rgba[pixel+2]=data[color+2];
        rgba[pixel+3]=mask<0?0:255;
      }
    },
    draw(rows) {
      gl.viewport(0,0,canvas.width,canvas.height);
      gl.uniform1f(fraction,rows/maxRows);
      gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,columns*2,maxRows*2,gl.RGBA,gl.UNSIGNED_BYTE,rgba);
      gl.drawArrays(gl.TRIANGLES,0,3);
    }
  };
};
