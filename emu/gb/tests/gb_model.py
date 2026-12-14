"""A plain model of the DMG, written apart from emu/gb/*.fs, for compare_gb.py.

The SM83 knows only the instructions that compare_gb.py puts in its programs (no CB prefix, no STOP, no opcodes
that do not exist); test_model.py checks them against the public data of SingleStepTests/sm83. A cartridge has no
mapper and no RAM. Everything else is worked out one T-state at a time, as the files of emu/gb say:
- An access of the CPU happens at the first T-state of its M-cycle; everything up to and including that T-state
  happens first. Between instructions the CPU looks at IE AND IF as they are at that T-state. An interrupt takes
  5 M-cycles, also out of HALT; a halted CPU waits an M-cycle at a time.
- SYS counts T-states from the boot value $ABCC; a write to DIV makes it 0. The signal of the timer is TAC bit 2
  AND the bit of SYS that TAC selects (9, 3, 5, 7); TIMA goes up when it falls, also on a write to DIV or TAC.
  After an overflow TIMA is 0 for 4 T-states, then it is TMA and interrupt 2 is requested; a write to TIMA in
  those 4 T-states cancels that; in the 4 T-states after it a write to TIMA is lost and one to TMA goes to TIMA.
- Serial (internal clock): at each fall of SYS bit 8 (also from a write to DIV) SB shifts left with 1 coming in;
  the 8th after the write of $81 to SC ends it (SC bit 7 0, interrupt 3).
- OAM DMA: a write at T starts it at T+8; byte i is copied at T+8+4i. From then for 640 T-states the CPU cannot
  reach OAM (reads $FF) nor the bus of the source (VRAM, or the outside one for the rest): it reads the byte that
  DMA moves and its writes are lost. A restarted DMA lets the old one go on until T+4; if that one is still
  running then, the buses stay held without a gap, and until T+8 the old one is the one on the bus.
- PPU, dots of a line from its T-state LINE_T: lines 0-143: mode 2 (no OAM scan on the line after the LCD is
  turned on: mode 0), at 76 VRAM can no longer be read and OAM can be written, at 80 the OAM scan (no objects
  when DMA holds OAM then) and mode 3 for 172 + SCX%8 + window + objects dots, then mode 0 and the line is drawn;
  at 452 of lines 0-152 LY is the next line, LY=LYC is false and (before lines 1-143) OAM cannot be read;
  at 454 LY=LYC is compared for the next line (before line 144 also mode 1 and interrupt 0). The STAT line's mode 2
  source is dots 452-455 of the line before (dots 0-3 of line 0), not mode 2; mode 0 counts for it from 78 + length
  (80 on the first line after LCD on, whose mode 0 before mode 3 does not count). Line 153: LY reads 0, LY=LYC
  compares 153 until dot 4 and 0 from dot 6; from 452 mode 0 (not for the STAT line) and OAM held. A halted CPU
  sees IF as it was 2 T-states before. At PC $0100 the PPU is at dot 396 of line 153; the frame in which the LCD
  is turned on is white. Reads and OAM writes see mode 3 end at 77 + length (79 on the first line after LCD
  on). HALT with IME 0 sees a request up to the end of its opcode's M-cycle. A line is drawn at the end of mode 3;
  when LCDC, SCY, SCX, the palettes, WY or WX were written from dot 76 to 78 + length, through the fetcher and the
  FIFOs dot by dot (draw_exact). The boot ROM's logo is in VRAM at the start.
"""

from apu_model import Apu

NEVER = 1 << 62
VECTOR = {1: 0x40, 2: 0x48, 4: 0x50, 8: 0x58, 16: 0x60}
SHIFT = (10, 4, 6, 8)


class Halt(Exception):
    pass


class Machine:
    def __init__(self, rom):
        self.rom = bytes(rom[:32768]) + bytes([255]) * max(0, 32768 - len(rom))
        self.mem = bytearray(65536)            # 8000-FFFF
        self.a, self.f, self.b, self.c, self.d, self.e, self.h, self.l = 0x01, 0xB0, 0x00, 0x13, 0x00, 0xD8, 0x01, 0x4D
        self.sp, self.pc = 0xFFFE, 0x0100
        self.ime = 0; self.ei = 0; self.halted = False; self.halt_bug = False
        self.ie = 0; self.if_ = 1
        self.t = 0; self.done = 0; self.trace = None; self.reads = []
        self.div_base = -0xABCC; self.tima = 0; self.tma = 0; self.tac = 0; self.sig = False
        self.reload_at = None; self.last_reload = -100
        self.sb = 0; self.sc = 0; self.left = 0
        self.keys = 0; self.p1 = 0
        self.apu = Apu(self)
        self.dma_reg = 0xFF; self.dma = None; self.old = None   # dma: src start hold old_src old_start; old: src start stop
        self.lcdc, self.stat_en, self.scy, self.scx, self.lyc = 0x91, 0, 0, 0, 0
        self.bgp, self.obp0, self.obp1, self.wy, self.wx = 0xFC, 0xFF, 0xFF, 0, 0
        self.line = 153; self.line_t = -396; self.mode = 1; self.ly = 0; self.lyc_flag = True; self.stat_line = False
        self.first_line = False; self.win_y = False; self.wly = 0; self.win_line = False; self.win_time = False
        self.oam_irq = False; self.oam_early = False; self.late_m2 = False; self.quiet_m0 = False; self.m0_early = False
        self.blank_frame = False
        self.m3 = 0; self.objs = []; self.bg = 0
        self.log = []; self.log_from = 0; self.log_until = 0; self.log_regs = None
        self.frame_done = False; self.if_hist = [self.if_] * 4
        self.pixels = bytearray(160 * 144)
        self.boot_vram()

    def boot_vram(self):
        """The logo of the header ($0104-$0133) as the boot ROM leaves it: each half-byte with its bits doubled in
        the low plane of two rows, tiles 1-24 from $8010; the (R) mark as tile 25; map $9904-, $9924-, $9910."""
        def doubled(n): return sum(3 << 2 * i for i in range(4) if n >> i & 1)
        a = 0x8010
        for i in range(48):
            b = self.rom[0x104 + i]
            self.mem[a] = self.mem[a + 2] = doubled(b >> 4); self.mem[a + 4] = self.mem[a + 6] = doubled(b & 15); a += 8
        for i, b in enumerate((0x3C, 0x42, 0xB9, 0xA5, 0xB9, 0xA5, 0x42, 0x3C)): self.mem[a + 2 * i] = b
        for i in range(12): self.mem[0x9904 + i] = i + 1; self.mem[0x9924 + i] = i + 13
        self.mem[0x9910] = 0x19

    # ---------------------------------------------------------------- time
    def sys(self, t): return t - self.div_base

    def signal(self, t): return bool(self.tac & 4) and bool(self.sys(t) >> (SHIFT[self.tac & 3] - 1) & 1)

    def tick(self, t):
        self.tima += 1
        if self.tima == 256: self.tima = 0; self.reload_at = t + 4

    def serial_edge(self):
        self.sb = (self.sb << 1 | 1) & 255; self.left -= 1
        if self.left == 0: self.sc &= 0x7F; self.if_ |= 8

    def catch_up(self, t):
        while self.done < t:
            self.done += 1; d = self.done
            if self.reload_at == d: self.tima = self.tma; self.if_ |= 4; self.last_reload = d; self.reload_at = None
            s = self.signal(d)
            if self.sig and not s: self.tick(d)
            self.sig = s
            if self.left and (self.sys(d) & 511) == 0: self.serial_edge()
            self.dma_dot(d)
            if self.lcdc & 128: self.ppu_dot(d)
            self.apu.dot(d)
            self.if_hist[d & 3] = self.if_

    # ---------------------------------------------------------------- DMA
    def dma_read(self, a):
        if a >= 0xE000: a -= 0x2000
        if a < 0x8000: return self.rom[a]
        if a < 0xA000: return self.mem[a]
        if a < 0xC000: return 0xFF
        return self.mem[a]

    def dma_dot(self, d):
        for k in ('old', 'dma'):
            x = self.dma if k == 'dma' else self.old
            if not x: continue
            last = x['stop'] if k == 'old' else x['start'] + 636
            if x['start'] <= d <= last and (d - x['start']) % 4 == 0:
                i = (d - x['start']) // 4; self.mem[0xFE00 + i] = self.dma_read(x['src'] << 8 | i)
        if self.dma and d >= self.dma['start'] + 640: self.dma = None
        if self.old and d >= self.old['stop']: self.old = None

    def dma_busy(self, t): return self.dma is not None and self.dma['hold'] <= t < self.dma['start'] + 640

    def src_at(self, t):
        if t < self.dma['start']: return self.dma['old_src'], self.dma['old_start']
        return self.dma['src'], self.dma['start']

    def dma_blocks(self, a, t):
        if not self.dma_busy(t): return False
        if 0xFE00 <= a < 0xFF00: return True
        if a >= 0xFE00: return False
        src, _ = self.src_at(t)
        return (0x80 <= src < 0xA0) == (0x8000 <= a < 0xA000)

    def dma_byte(self, t):
        src, start = self.src_at(t)
        return self.dma_read((src << 8) + min(159, (t - start) // 4))

    def dma_write(self, v, t):
        self.dma_reg = v
        running = self.dma is not None and t + 4 < self.dma['start'] + 640
        if running:
            old = self.dma; self.old = {'src': old['src'], 'start': old['start'], 'stop': t + 4}
            self.dma = {'src': v, 'start': t + 8, 'hold': old['hold'], 'old_src': old['src'], 'old_start': old['start']}
        else:
            if self.dma is not None:   # it ends on its own by T+4
                self.old = {'src': self.dma['src'], 'start': self.dma['start'], 'stop': self.dma['start'] + 636}
            self.dma = {'src': v, 'start': t + 8, 'hold': t + 8, 'old_src': v, 'old_start': t + 8}

    # ---------------------------------------------------------------- PPU
    def stat_cond(self):
        if not self.lcdc & 128: return bool(self.stat_en & 64 and self.lyc_flag)
        c = self.stat_en & {0: 0 if self.quiet_m0 else 8, 1: 16, 3: 8 if self.m0_early else 0}.get(self.mode, 0)
        return bool(c or (self.stat_en & 64 and self.lyc_flag) or (self.stat_en & 32 and self.oam_irq))

    def stat_check(self):
        c = self.stat_cond()
        if c and not self.stat_line: self.if_ |= 2
        self.stat_line = c

    def lyc_check(self): self.lyc_flag = self.ly == self.lyc

    def line_start(self):
        self.oam_early = False; self.ly = self.line; self.oam_irq = self.line == 0 and not self.first_line
        if self.line < 144:
            if self.line == self.wy: self.win_y = True
            self.mode = 0 if self.first_line else 2
        elif self.line == 144:
            self.mode = 1; self.frame_done = True; self.win_y = False; self.wly = 0; self.blank_frame = False
        self.lyc_check(); self.stat_check()

    def ppu_dot(self, d):
        x = d - self.line_t
        if x == 456:
            self.line_t += 456; self.first_line = False; self.line = (self.line + 1) % 154; x = 0
        if x == 0: self.line_start()
        elif x == 4 and self.line == 0 and self.oam_irq: self.oam_irq = False; self.stat_check()
        elif x == 4 and self.line == 153: self.ly = 0; self.lyc_flag = False; self.stat_check()
        elif x == 6 and self.line == 153: self.lyc_check(); self.stat_check()
        elif x == 76 and self.line < 144 and not self.first_line: self.late_m2 = True; self.log_start()
        elif x == 80 and self.line < 144: self.mode3_start(d)
        elif self.mode == 3 and x == 78 + self.m3 and not self.first_line: self.m0_early = True; self.stat_check()
        elif self.mode == 3 and x == 80 + self.m3: self.hblank_start()
        elif x == 452 and self.line == 153:
            self.mode = 0; self.quiet_m0 = True; self.oam_early = True; self.stat_check()
        elif x == 452 and self.line < 153:
            self.ly = self.line + 1; self.lyc_flag = False; self.oam_early = self.line < 143; self.oam_irq = self.line < 144
            self.stat_check()
        elif x == 454 and self.line < 153:   # LY=LYC for the next line, and the V-blank interrupt
            self.lyc_check()
            if self.line == 143: self.mode = 1; self.if_ |= 1
            self.stat_check()

    def mode3_start(self, d):
        self.objs = []
        hidden = self.dma is not None and self.dma['hold'] < d < self.dma['start'] + 640
        if not hidden:
            y = self.line + 16; h = 16 if self.lcdc & 4 else 8
            for i in range(40):
                if len(self.objs) < 10 and 0 <= y - self.mem[0xFE00 + 4 * i] < h: self.objs.append(i)
            self.objs.sort(key=lambda i: (self.mem[0xFE01 + 4 * i], i))
        self.win_line = self.win_y and (self.lcdc & 33) == 33 and self.wx < 167
        self.win_time = self.win_y and self.lcdc & 32 and self.wx < 166      # for the length: not LCDC bit 0, not WX 166
        self.late_m2 = False; self.quiet_m0 = False; self.mode = 3; self.m3 = self.mode3_length(); self.stat_check()
        if self.first_line: self.log_start()
        self.log_until = self.line_t + 78 + self.m3

    def log_start(self):     # dot 76: the fetcher starts
        self.log = []; self.log_from = self.line_t + 76; self.log_until = NEVER

    def log_write(self, k, v, t):
        if self.log_from <= t <= self.log_until and self.lcdc & 128 and len(self.log) < 64:
            if not self.log: self.log_regs = [self.lcdc, self.scy, self.scx, self.bgp, self.obp0, self.obp1, self.wy, self.wx]
            self.log.append((t - self.line_t, k, v))

    def mode3_length(self):
        last = -1; n = 172 + (self.scx & 7); wx = self.wx - 7
        if self.win_time:
            n += 6
            if self.wx == 0 and self.scx & 7: n += 1
        if not self.lcdc & 2: return n
        for i in self.objs:
            x = self.mem[0xFE01 + 4 * i]
            if x >= 168: continue
            sx = x - 8
            if self.win_time and sx >= wx: tile = ((sx - wx) >> 3) + 4096; k = (sx - wx) & 7
            elif x == 0: tile = 0; k = 0                                  # X 0: 11, whatever SCX is
            else: v = x + (self.scx & 7); tile = v >> 3; k = v & 7
            pen = 6 if tile == last else max(0, 5 - k) + 6
            last = tile; n += pen
        return n

    def tile_row(self, tile, row, signed):
        a = (0x9000 + (tile - 256 if tile & 128 else tile) * 16) if signed else 0x8000 + tile * 16
        a += row * 2
        return self.mem[a], self.mem[a + 1]

    @staticmethod
    def colour(lo, hi, bit): return (hi >> bit & 1) << 1 | lo >> bit & 1

    def bg_colour(self, x):
        if not self.lcdc & 1: return 0
        if self.win_line and x >= self.wx - 7:
            wx = x - (self.wx - 7); base = 0x9C00 if self.lcdc & 64 else 0x9800
            tile = self.mem[base + (self.wly >> 3) * 32 + (wx >> 3)]; row = self.wly & 7; col = wx & 7
        else:
            sx = (x + self.scx) & 255; sy = (self.line + self.scy) & 255; base = 0x9C00 if self.lcdc & 8 else 0x9800
            tile = self.mem[base + (sy >> 3) * 32 + (sx >> 3)]; row = sy & 7; col = sx & 7
        lo, hi = self.tile_row(tile, row, not self.lcdc & 16)
        return self.colour(lo, hi, 7 - col)

    def obj_colour(self, x, i):
        o = 0xFE00 + 4 * i; col = x - (self.mem[o + 1] - 8)
        if col < 0 or col > 7: return 0
        row = self.line + 16 - self.mem[o]; attr = self.mem[o + 3]; h = 16 if self.lcdc & 4 else 8
        if attr & 64: row = h - 1 - row
        if attr & 32: col = 7 - col
        tile = self.mem[o + 2] & (254 if self.lcdc & 4 else 255)
        lo, hi = self.tile_row(tile, row, False)
        return self.colour(lo, hi, 7 - col)

    def draw_pixel(self, x):
        if self.blank_frame: self.pixels[self.line * 160 + x] = 0; return   # the first frame after LCD on: white
        c = self.bg_colour(x); shade = self.bgp >> 2 * c & 3
        if self.lcdc & 2:
            for i in self.objs:
                k = self.obj_colour(x, i)
                if k:
                    attr = self.mem[0xFE03 + 4 * i]
                    if not (attr & 128 and c): shade = (self.obp1 if attr & 16 else self.obp0) >> 2 * k & 3
                    break
        self.pixels[self.line * 160 + x] = shade

    def hblank_start(self):
        if self.log and not self.blank_frame: self.wly += self.draw_exact()
        else:
            for x in range(160): self.draw_pixel(x)
            if self.win_line: self.wly += 1
        self.mode = 0; self.m0_early = False; self.stat_check()

    def draw_exact(self):
        """The line through the fetcher and the FIFOs, dot by dot, with the writes of the log; returns the windows
        started. Dots of the line: the fetcher starts at 76, SCX%8 is taken at 82, pixel x leaves at 90 + x + SCX%8
        without objects or window."""
        log = self.log; regs = self.log_regs; ly = self.line; mem = self.mem
        def at(k, q):
            v = regs[k]
            for w in log:
                if w[1] == k and w[0] <= q: v = w[2]
            return v
        def tile_row(tile, row, signed): return self.tile_row(tile, row, signed)
        pending = list(self.objs)
        n = regs[2] & 7; px = -8 - n
        fifo = []; ofifo = []; s = 0; fx = 0; inwin = False; first = True
        ob = 0; obj = None; olo = ohi = 0; tile = lo = hi = 0
        trig = None; held = False; w5 = False; wrow = self.wly; ntrig = 0
        for dot in range(76, 500):
            r = [at(k, dot) for k in range(8)]; lcdc = r[0]
            if dot == 82: n = r[2] & 7; px = -8 - n
            x = px
            if x >= 160: break
            match = x == at(7, dot - 1) - 7
            w5 = w5 or lcdc & 32
            if not inwin and self.win_y and lcdc & 33 == 33 and (match or held) and x >= -7 and ob == 0 and not first:
                inwin = True; fifo = []; s = -1 if x == -7 and n else 0; fx = 0; trig = x      # the window starts
                if ntrig: wrow += 1
                ntrig += 1
            elif match and x != trig and not fifo and ob == 0 and not first and self.win_y and w5 and lcdc & 1:
                fifo = [0]                             # WX met at the start of a tile without the window: a pixel
            held = match
            if s <= 5:                                 # the fetcher: 1 tile, 3 low, 5 high
                if s == 1 and inwin and not lcdc & 32: inwin = False     # the window ends at the start of a tile
                if s == 1:
                    if inwin:
                        base = 0x9C00 if lcdc & 64 else 0x9800
                        tile = mem[base + ((wrow & 255) >> 3) * 32 + (fx & 31)]
                    else:
                        base = 0x9C00 if lcdc & 8 else 0x9800
                        tile = mem[base + (((ly + r[1]) & 255) >> 3) * 32 + (((r[2] - n + 1 + 8 * fx) >> 3) & 31)]
                row = (wrow & 7) if inwin else ((ly + r[1]) & 7)
                if s == 3: lo = tile_row(tile, row, not lcdc & 16)[0]
                if s == 5: hi = tile_row(tile, row, not lcdc & 16)[1]
                step = s; s += 1
            else:                                      # 6 on: a push when the FIFO is empty
                step = s
                if not fifo and ob == 0:
                    if first: fifo = [0] * 8; first = False
                    else: fifo = [(hi >> b & 1) << 1 | (lo >> b & 1) for b in range(7, -1, -1)]; fx += 1
                    s = 1; step = 0
            en = at(0, dot + 1) & 2
            if ob:                                     # an object fetch: 6 dots, the pixels wait
                ob += 1; o = 0xFE00 + 4 * obj
                h = 16 if lcdc & 4 else 8; rw = ly + 16 - mem[o]
                if mem[o + 3] & 64: rw = h - 1 - rw
                t_ = mem[o + 2] & (254 if h == 16 else 255)
                if ob == 5: olo = tile_row(t_, rw & h - 1, False)[0]
                if ob == 7:
                    ohi = tile_row(t_, rw & h - 1, False)[1]
                    attr = mem[o + 3]; bits = range(8) if attr & 32 else range(7, -1, -1)
                    new = [((ohi >> b & 1) << 1 | (olo >> b & 1), attr) for b in bits]
                    for i in range(8):
                        if i >= len(ofifo): ofifo.append(new[i])
                        elif ofifo[i][0] == 0: ofifo[i] = new[i]
                    ob = 0; obj = None
                else: continue
            while pending and mem[0xFE01 + 4 * pending[0]] - 8 <= x and not en: pending.pop(0)
            if pending and mem[0xFE01 + 4 * pending[0]] - 8 <= x:
                if step >= 5 and fifo: obj = pending.pop(0); ob = 1
                continue
            if fifo:                                   # a pixel leaves
                c = fifo.pop(0); oc = ofifo.pop(0) if ofifo else (0, 0)
                if x >= 0:
                    x0 = 1 if x == 0 else 0
                    pal = at(3, dot + 1) | (0 if x == 0 else at(3, dot))
                    lc = at(0, dot + x0)
                    if not lc & 1: c = 0
                    sh = pal >> 2 * c & 3
                    if oc[0] and lc & 2 and not (oc[1] & 128 and c):
                        sh = at(5 if oc[1] & 16 else 4, dot + 1) >> 2 * oc[0] & 3
                    self.pixels[ly * 160 + x] = sh
                px += 1
        return ntrig

    def read_mode(self, t):
        if self.mode == 3 and t - self.line_t >= 77 + self.m3 + (2 if self.first_line else 0): return 0
        return self.mode

    # ---------------------------------------------------------------- memory
    def joy_low(self):
        n = 0
        if not self.p1 & 16: n |= self.keys & 15
        if not self.p1 & 32: n |= self.keys >> 4
        return n

    def set_keys(self, k):
        old = self.joy_low(); self.keys = k
        if self.joy_low() & ~old: self.if_ |= 16

    def peek(self, a, t):
        on = self.lcdc & 128
        if self.dma_blocks(a, t): return self.dma_byte(t) if a < 0xFE00 else 0xFF
        if a < 0x8000: return self.rom[a]
        if a < 0xA000: return 0xFF if on and (self.read_mode(t) == 3 or self.late_m2) else self.mem[a]
        if a < 0xC000: return 0xFF
        if a < 0xE000: return self.mem[a]
        if a < 0xFE00: return self.mem[a - 0x2000]
        if a < 0xFF00:
            if on and (self.read_mode(t) in (2, 3) or self.oam_early): return 0xFF
            return self.mem[a] if a < 0xFEA0 else 0
        if 0xFF80 <= a < 0xFFFF: return self.mem[a]
        return self.reg(a, t)

    def reg(self, a, t):
        if a == 0xFF00: return 0xC0 | self.p1 | (self.joy_low() ^ 15)
        if a == 0xFF01: return self.sb
        if a == 0xFF02: return self.sc | 0x7E
        if a == 0xFF04: return self.sys(t) >> 8 & 255
        if a == 0xFF05: return self.tima
        if a == 0xFF06: return self.tma
        if a == 0xFF07: return self.tac | 0xF8
        if a == 0xFF0F: return self.if_ | 0xE0
        if 0xFF10 <= a < 0xFF40: return self.apu.read(a, t)
        if a == 0xFF41:
            v = 0x80 | self.stat_en | (4 if self.lyc_flag else 0)
            return v | self.read_mode(t) if self.lcdc & 128 else v
        regs = {0xFF40: self.lcdc, 0xFF42: self.scy, 0xFF43: self.scx, 0xFF44: 0 if self.line == 153 and self.lcdc & 128 else self.ly, 0xFF45: self.lyc,
                0xFF46: self.dma_reg, 0xFF47: self.bgp, 0xFF48: self.obp0, 0xFF49: self.obp1, 0xFF4A: self.wy,
                0xFF4B: self.wx, 0xFFFF: self.ie}
        return regs.get(a, 0xFF)

    def poke(self, a, v, t):
        on = self.lcdc & 128
        if self.dma_blocks(a, t): return
        if a < 0x8000 or 0xA000 <= a < 0xC000: return
        if a < 0xA000:
            if not (on and self.mode == 3): self.mem[a] = v
        elif a < 0xE000: self.mem[a] = v
        elif a < 0xFE00: self.mem[a - 0x2000] = v
        elif a < 0xFF00:
            if a < 0xFEA0 and not (on and (self.mode == 2 and not self.late_m2 or self.read_mode(t) == 3)): self.mem[a] = v
        elif 0xFF80 <= a < 0xFFFF: self.mem[a] = v
        else: self.reg_write(a, v, t)

    def reg_write(self, a, v, t):
        if a == 0xFF00:
            old = self.joy_low(); self.p1 = v & 0x30
            if self.joy_low() & ~old: self.if_ |= 16
        elif a == 0xFF01: self.sb = v
        elif a == 0xFF02:
            self.sc = v & 0x81; self.left = 8 if self.sc == 0x81 else 0
        elif a == 0xFF04:
            if self.left and self.sys(t) & 256: self.serial_edge()
            if self.sig: self.tick(t)
            self.apu.div_write(t); self.div_base = t; self.sig = False
        elif a == 0xFF05:
            if self.reload_at is not None: self.reload_at = None; self.tima = v
            elif t >= self.last_reload + 4: self.tima = v
        elif a == 0xFF06:
            self.tma = v
            if t < self.last_reload + 4: self.tima = v
        elif a == 0xFF07:
            old = self.sig; self.tac = v & 7; new = self.signal(t)
            if old and not new: self.tick(t)
            self.sig = new
        elif a == 0xFF0F: self.if_ = v & 31
        elif a == 0xFF40:
            self.log_write(0, v, t); start = v & 128 and not self.lcdc & 128
            if start:
                self.line_t = t; self.line = 0; self.first_line = True; self.win_y = False; self.wly = 0; self.blank_frame = True
                self.mode = 0; self.ly = 0; self.lyc_check(); self.quiet_m0 = True
            if not v & 128 and self.lcdc & 128:
                self.log = []; self.log_until = 0
                self.late_m2 = False; self.oam_irq = False; self.m0_early = False; self.oam_early = False; self.mode = 0; self.ly = 0; self.line = 0
            self.lcdc = v; self.stat_check()
            if start: self.line_start()
        elif a == 0xFF41:
            if self.lcdc & 128 and not self.stat_line:
                en = self.stat_en; self.stat_en = 0x78
                if self.stat_cond(): self.if_ |= 2; self.stat_line = True
                self.stat_en = en
            self.stat_en = v & 0x78; self.stat_check()
        elif a == 0xFF45:
            self.lyc = v
            if self.lcdc & 128: self.lyc_check(); self.stat_check()
        elif a == 0xFF46: self.dma_write(v, t)
        elif a in (0xFF42, 0xFF43, 0xFF47, 0xFF48, 0xFF49, 0xFF4A, 0xFF4B):
            self.log_write({0xFF42: 1, 0xFF43: 2, 0xFF47: 3, 0xFF48: 4, 0xFF49: 5, 0xFF4A: 6, 0xFF4B: 7}[a], v, t)
            setattr(self, {0xFF42: 'scy', 0xFF43: 'scx', 0xFF47: 'bgp', 0xFF48: 'obp0', 0xFF49: 'obp1', 0xFF4A: 'wy',
                           0xFF4B: 'wx'}[a], v)
        elif a == 0xFFFF: self.ie = v
        elif 0xFF10 <= a < 0xFF40: self.apu.write(a, v, t)

    # ---------------------------------------------------------------- bus of the CPU
    def rd(self, a):
        a &= 0xFFFF; t = self.t
        if self.trace is not None:
            v = self.mem[a]; self.trace.append((a, 'r'))
        else:
            self.catch_up(t); v = self.peek(a, t)
            if a >= 0xFE00 or 0x8000 <= a < 0xA000: self.reads.append(v)
        self.t += 4
        return v

    def wr(self, a, v):
        a &= 0xFFFF; t = self.t
        if self.trace is not None: self.mem[a] = v; self.trace.append((a, 'w'))
        else: self.catch_up(t); self.poke(a, v, t)
        self.t += 4

    def idle(self):
        if self.trace is not None: self.trace.append((None, '-'))
        self.t += 4

    def imm(self):
        v = self.rd(self.pc); self.pc = (self.pc + 1) & 0xFFFF
        return v

    def imm16(self): lo = self.imm(); return self.imm() << 8 | lo

    def push(self, v):
        self.sp = (self.sp - 1) & 0xFFFF; self.wr(self.sp, v >> 8)
        self.sp = (self.sp - 1) & 0xFFFF; self.wr(self.sp, v & 255)

    def pop(self):
        lo = self.rd(self.sp); self.sp = (self.sp + 1) & 0xFFFF
        hi = self.rd(self.sp); self.sp = (self.sp + 1) & 0xFFFF
        return hi << 8 | lo

    # ---------------------------------------------------------------- registers
    def get(self, r):
        if r == 6: return self.rd(self.h << 8 | self.l)
        return (self.b, self.c, self.d, self.e, self.h, self.l, None, self.a)[r]

    def put(self, r, v):
        if r == 6: self.wr(self.h << 8 | self.l, v)
        else: setattr(self, 'bcdehl-a'[r], v)

    def pair(self, p):   # 0 BC, 1 DE, 2 HL, 3 SP
        return self.sp if p == 3 else getattr(self, 'bdh'[p]) << 8 | getattr(self, 'cel'[p])

    def set_pair(self, p, v):
        v &= 0xFFFF
        if p == 3: self.sp = v
        else: setattr(self, 'bdh'[p], v >> 8); setattr(self, 'cel'[p], v & 255)

    def flags(self, z, n, h, c): self.f = (128 if z else 0) | (64 if n else 0) | (32 if h else 0) | (16 if c else 0)

    def alu(self, k, v):
        a = self.a; cy = self.f >> 4 & 1
        if k in (0, 1):
            c = cy if k == 1 else 0; r = a + v + c
            self.flags((r & 255) == 0, 0, (a & 15) + (v & 15) + c > 15, r > 255); self.a = r & 255
        elif k in (2, 3, 7):
            c = cy if k == 3 else 0; r = a - v - c
            self.flags((r & 255) == 0, 1, (a & 15) < (v & 15) + c, r < 0)
            if k != 7: self.a = r & 255
        elif k == 4: self.a = a & v; self.flags(self.a == 0, 0, 1, 0)
        elif k == 5: self.a = a ^ v; self.flags(self.a == 0, 0, 0, 0)
        else: self.a = a | v; self.flags(self.a == 0, 0, 0, 0)

    def cond(self, k): return (not self.f & 128, bool(self.f & 128), not self.f & 16, bool(self.f & 16))[k]

    # ---------------------------------------------------------------- instructions
    def execute(self):
        op = self.rd(self.pc)
        if self.halt_bug: self.halt_bug = False
        else: self.pc = (self.pc + 1) & 0xFFFF
        if op == 0x00: return
        if (op & 0xCF) == 0x01: self.set_pair(op >> 4, self.imm16()); return
        if op in (0x02, 0x12): self.wr(self.pair(op >> 4), self.a); return
        if op in (0x0A, 0x1A): self.a = self.rd(self.pair(op >> 4)); return
        if op in (0x22, 0x32, 0x2A, 0x3A):
            hl = self.pair(2)
            if op & 8: self.a = self.rd(hl)
            else: self.wr(hl, self.a)
            self.set_pair(2, hl + (1 if (op & 0x10) == 0 else -1)); return
        if (op & 0xC7) == 0x03:
            p = op >> 4 & 3; self.set_pair(p, self.pair(p) + (-1 if op & 8 else 1)); self.idle(); return
        if (op & 0xC7) == 0x04:
            r = op >> 3; v = self.get(r); w = (v + 1) & 255
            self.f = (self.f & 16) | (128 if w == 0 else 0) | (32 if (v & 15) == 15 else 0); self.put(r, w); return
        if (op & 0xC7) == 0x05:
            r = op >> 3; v = self.get(r); w = (v - 1) & 255
            self.f = (self.f & 16) | (128 if w == 0 else 0) | 64 | (32 if (v & 15) == 0 else 0); self.put(r, w); return
        if (op & 0xC7) == 0x06: v = self.imm(); self.put(op >> 3, v); return
        if (op & 0xCF) == 0x09:
            hl = self.pair(2); v = self.pair(op >> 4); r = hl + v
            self.f = (self.f & 128) | (32 if (hl & 0xFFF) + (v & 0xFFF) > 0xFFF else 0) | (16 if r > 0xFFFF else 0)
            self.set_pair(2, r); self.idle(); return
        if op in (0x07, 0x0F, 0x17, 0x1F):
            a = self.a; cy = self.f >> 4 & 1
            if op == 0x07: c = a >> 7; a = (a << 1 | c) & 255
            elif op == 0x0F: c = a & 1; a = a >> 1 | c << 7
            elif op == 0x17: c = a >> 7; a = (a << 1 | cy) & 255
            else: c = a & 1; a = a >> 1 | cy << 7
            self.a = a; self.flags(0, 0, 0, c); return
        if op == 0x18: e = self.imm(); self.pc = (self.pc + (e ^ 128) - 128) & 0xFFFF; self.idle(); return
        if op in (0x20, 0x28, 0x30, 0x38):
            e = self.imm()
            if self.cond(op >> 3 & 3): self.pc = (self.pc + (e ^ 128) - 128) & 0xFFFF; self.idle()
            return
        if op == 0x27:
            a = self.a; n = self.f & 64; h = self.f & 32; c = self.f & 16; adj = 0
            if h or (not n and (a & 15) > 9): adj |= 6
            if c or (not n and a > 0x99): adj |= 0x60; c = 16
            a = (a - adj if n else a + adj) & 255
            self.a = a; self.f = (128 if a == 0 else 0) | n | (16 if c else 0); return
        if op == 0x2F: self.a ^= 255; self.f |= 0x60; return
        if op == 0x37: self.f = (self.f & 128) | 16; return
        if op == 0x3F: self.f = (self.f & 128) | (self.f & 16 ^ 16); return
        if op == 0x76:
            if not self.ime: self.catch_up(self.t)          # IME 0: a request up to the next M-cycle counts
            if not self.ime and self.ie & self.if_ & 31:
                if self.ei == 2: self.pc = (self.pc - 1) & 0xFFFF
                else: self.halt_bug = True
            else: self.halted = True
            return
        if 0x40 <= op < 0x80: v = self.get(op & 7); self.put(op >> 3 & 7, v); return
        if 0x80 <= op < 0xC0: self.alu(op >> 3 & 7, self.get(op & 7)); return
        if (op & 0xC7) == 0xC6: self.alu(op >> 3 & 7, self.imm()); return
        if op in (0xC0, 0xC8, 0xD0, 0xD8):
            self.idle()
            if self.cond(op >> 3 & 3): self.pc = self.pop(); self.idle()
            return
        if op in (0xC9, 0xD9):
            self.pc = self.pop(); self.idle()
            if op == 0xD9: self.ime = 1
            return
        if (op & 0xCF) == 0xC1:
            v = self.pop(); p = op >> 4 & 3
            if p == 3: self.a = v >> 8; self.f = v & 0xF0
            else: self.set_pair(p, v)
            return
        if (op & 0xCF) == 0xC5:
            p = op >> 4 & 3; self.idle(); self.push(self.a << 8 | self.f if p == 3 else self.pair(p)); return
        if op == 0xC3: self.pc = self.imm16(); self.idle(); return
        if op in (0xC2, 0xCA, 0xD2, 0xDA):
            n = self.imm16()
            if self.cond(op >> 3 & 3): self.pc = n; self.idle()
            return
        if op == 0xCD: n = self.imm16(); self.idle(); self.push(self.pc); self.pc = n; return
        if op in (0xC4, 0xCC, 0xD4, 0xDC):
            n = self.imm16()
            if self.cond(op >> 3 & 3): self.idle(); self.push(self.pc); self.pc = n
            return
        if (op & 0xC7) == 0xC7: self.idle(); self.push(self.pc); self.pc = op & 0x38; return
        if op == 0xE0: n = self.imm(); self.wr(0xFF00 | n, self.a); return
        if op == 0xF0: n = self.imm(); self.a = self.rd(0xFF00 | n); return
        if op == 0xE2: self.wr(0xFF00 | self.c, self.a); return
        if op == 0xF2: self.a = self.rd(0xFF00 | self.c); return
        if op == 0xEA: self.wr(self.imm16(), self.a); return
        if op == 0xFA: self.a = self.rd(self.imm16()); return
        if op == 0xE9: self.pc = self.pair(2); return
        if op == 0xF9: self.sp = self.pair(2); self.idle(); return
        if op == 0xF3: self.ime = 0; self.ei = 0; return
        if op == 0xFB:
            if not self.ime and not self.ei: self.ei = 1
            return
        raise ValueError(f'opcode {op:02X} at {(self.pc - 1) & 0xFFFF:04X} is not in the model')

    def interrupt(self):
        self.halted = False; self.ime = 0; self.idle(); self.idle()
        self.sp = (self.sp - 1) & 0xFFFF; self.wr(self.sp, self.pc >> 8)
        p = self.ie & self.if_ & 31; bit = p & -p; self.if_ &= ~bit     # chosen now: a later request waits
        self.sp = (self.sp - 1) & 0xFFFF; self.wr(self.sp, self.pc & 255)
        self.pc = VECTOR[bit] if p else 0
        self.idle()

    def step(self):
        """An instruction, an interrupt, an M-cycle of HALT, or the end of HALT."""
        self.catch_up(self.t)
        if self.halted: pending = self.ie & self.if_hist[(self.t - 2) & 3] & 31   # IF 2 T-states before
        else: pending = self.ie & self.if_ & 31
        if pending and self.ime: self.interrupt(); return
        if pending and self.halted: self.halted = False; return
        if self.halted: self.t += 4; return
        if self.ei == 1:
            self.ei = 2; self.execute()
            if self.ei == 2: self.ime = 1; self.ei = 0
            return
        self.execute()

    def frame(self, keys):
        """As FRAME of gb.fs: to the end of the step at or after the start of V-blank, or 70224 T-states."""
        self.set_keys(keys); self.frame_done = False; self.reads = []; self.apu.samples = []; target = self.t + 70224
        while True:
            self.step(); self.catch_up(self.t)
            if self.frame_done or self.t >= target: return

    def state(self):
        return [self.t, self.a << 8 | self.f, self.pair(0), self.pair(1), self.pair(2), self.sp, self.pc, self.ime,
                int(self.halted), self.if_, self.ie, self.ly, self.mode, int(self.lyc_flag), int(self.stat_line),
                self.tima, self.sys(self.t), self.sb, self.sc, self.line, self.line_t, self.ei]
