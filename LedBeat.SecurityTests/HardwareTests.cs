using LedBeat.Ec;

namespace LedBeat.SecurityTests;

public static class HardwareTests
{
    public static IEnumerable<(string Name, Action Run)> All()
    {
        yield return ("allowlist accepts documented board + EC 0x55 0x70", () =>
        {
            var board = new BoardIdentity { BoardManufacturer = "IP3", BoardProduct = "ARN39-140H-YD" };
            Check.Equal(null, HardwareAllowlist.Validate(board, 0x55, 0x70), "valid board/chip");
            HardwareAllowlist.EnsureAllowed(board, 0x55, 0x70);
        });

        yield return ("allowlist accepts combined product token", () =>
        {
            var board = new BoardIdentity { BoardManufacturer = " IP3 ", BoardProduct = " ip3  arn39-140h-yd " };
            Check.Equal(null, HardwareAllowlist.Validate(board, 0x55, 0x70), "normalized combined product");
        });

        yield return ("allowlist rejects board mismatch / empty / incomplete", () =>
        {
            Check.True(HardwareAllowlist.Validate(new BoardIdentity { BoardManufacturer = "IP3", BoardProduct = "OTHER" }, 0x55, 0x70) != null, "wrong product");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity { BoardManufacturer = "OTHER", BoardProduct = "ARN39-140H-YD" }, 0x55, 0x70) != null, "wrong manufacturer");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity { BoardManufacturer = "", BoardProduct = "ARN39-140H-YD" }, 0x55, 0x70) != null, "empty manufacturer");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity { BoardManufacturer = "IP3", BoardProduct = "" }, 0x55, 0x70) != null, "empty product");
            Check.True(HardwareAllowlist.Validate(null, 0x55, 0x70) != null, "null board");
        });

        yield return ("allowlist rejects unsupported or incomplete chip IDs", () =>
        {
            var board = new BoardIdentity { BoardManufacturer = "IP3", BoardProduct = "ARN39-140H-YD" };
            foreach (var (a, b) in new (byte, byte)[] { (0x81, 0x70), (0x85, 0x70), (0x89, 0x70), (0x90, 0x70), (0x55, 0x71), (0x00, 0x00), (0x55, 0x00) })
                Check.True(HardwareAllowlist.Validate(board, a, b) != null, $"chip 0x{a:X2}/0x{b:X2} harus ditolak");
        });

        yield return ("allowlist accepts Axioo Mybook Hype 5 AMD X6 (2430N) with IT5570", () =>
        {
            var board = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            Check.Equal(null, HardwareAllowlist.Validate(board, 0x55, 0x70), "Axioo board/chip");
            HardwareAllowlist.EnsureAllowed(board, 0x55, 0x70);
            Check.True(HardwareAllowlist.IsAxiooBoard(board), "IsAxiooBoard true");
        });

        yield return ("allowlist rejects Axioo mismatch and other Axioo models", () =>
        {
            var x6 = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            Check.True(HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = x6.BoardManufacturer, BoardProduct = x6.BoardProduct,
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = "Mybook Hype 5 AMD",
                SystemSku = x6.SystemSku
            }, 0x55, 0x70) != null, "system product mismatch");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = x6.BoardManufacturer, BoardProduct = x6.BoardProduct,
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = x6.SystemProduct,
                SystemSku = "9999N"
            }, 0x55, 0x70) != null, "SKU mismatch");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = x6.BoardManufacturer, BoardProduct = x6.BoardProduct,
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = x6.SystemProduct,
                SystemSku = ""
            }, 0x55, 0x70) != null, "empty SKU must fail closed");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = x6.BoardManufacturer, BoardProduct = x6.BoardProduct,
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = x6.SystemProduct,
                SystemSku = "   "
            }, 0x55, 0x70) != null, "whitespace SKU must fail closed");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = x6.BoardManufacturer, BoardProduct = x6.BoardProduct,
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = x6.SystemProduct,
                SystemSku = null
            }, 0x55, 0x70) != null, "null SKU must fail closed");
            Check.Equal(null, HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = x6.BoardManufacturer, BoardProduct = x6.BoardProduct,
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = x6.SystemProduct,
                SystemSku = " 2430n "
            }, 0x55, 0x70), "SKU comparison is trimmed and case-insensitive");
            Check.True(HardwareAllowlist.Validate(new BoardIdentity
            {
                BoardManufacturer = "Axioo", BoardProduct = "Mybook Hype 5 AMD",
                SystemManufacturer = x6.SystemManufacturer, SystemProduct = x6.SystemProduct,
                SystemSku = x6.SystemSku
            }, 0x55, 0x70) != null, "other Axioo board");
            Check.True(HardwareAllowlist.Validate(x6, 0x55, 0x71) != null, "unsupported chip on Axioo");
        });

        yield return ("controller rejects Axioo when backlight registers are not a known Fn+F9 state", () =>
        {
            var board = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            var provider = new MockBoardProvider(board);
            var transport = new MockEcTransport();
            transport.Regs[LedController.RegKblt] = 0x33;
            transport.Regs[LedController.RegDcr1] = 0x33;
            transport.Regs[LedController.RegGpcra1] = 0x00;
            using var ctrl = LedController.Open(provider, transport, new MemoryEcBaselineStore(), () => 0, 240, _ => { });
            var ex = Check.Throws<EcException>(() => ctrl.BeginControl(), "unknown Axioo state");
            Check.Contains("Fn+F9", ex.Message, "actionable message");
            Check.Equal(0, transport.Writes.Count, "no writes on unknown state");
        });

        yield return ("controller rejects Axioo states inconsistent with the captured register table", () =>
        {
            var board = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            foreach (var (kblt, gpcra, dcr, ctr) in new (byte, byte, byte, byte)[]
                     {
                         (0x00, 0x00, 0xB8, 0xB8), // off must be GPIO
                         (0x5C, 0x40, 0x5C, 0xB8), // dim must be PWM
                         (0x5C, 0x00, 0xB8, 0xB8), // dim duty must track KBLT
                         (0xB8, 0x00, 0x5C, 0xB8), // bright duty must track KBLT
                         (0xB8, 0x00, 0xB8, 0xFF)  // unexpected PWM period
                     })
            {
                var transport = new MockEcTransport();
                transport.Regs[LedController.RegKblt] = kblt;
                transport.Regs[LedController.RegGpcra1] = gpcra;
                transport.Regs[LedController.RegDcr1] = dcr;
                transport.Regs[LedController.RegCtr0] = ctr;
                using var ctrl = LedController.Open(new MockBoardProvider(board), transport,
                    new MemoryEcBaselineStore(), () => 0, 240, _ => { });
                Check.Throws<EcException>(() => ctrl.BeginControl(),
                    $"KBLT=0x{kblt:X2} GPCRA1=0x{gpcra:X2} DCR1=0x{dcr:X2} CTR0=0x{ctr:X2}");
                Check.Equal(0, transport.Writes.Count, "no writes for rejected pattern");
            }
        });

        yield return ("controller accepts Axioo off/dim/max Fn+F9 states without writes at open", () =>
        {
            var board = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            // Values captured on the physical unit (BIOS 8.12, EC rev 0x02), plus the
            // bright+GPIO state left behind after a previous baseline restore.
            foreach (var (kblt, gpcra, dcr) in new (byte, byte, byte)[]
                     { (0x00, 0x40, 0xB8), (0x5C, 0x00, 0x5C), (0xB8, 0x00, 0xB8), (0xB8, 0x40, 0xB8), (0x5C, 0x01, 0x5C) })
            {
                var transport = new MockEcTransport();
                transport.Regs[LedController.RegKblt] = kblt;
                transport.Regs[LedController.RegGpcra1] = gpcra;
                transport.Regs[LedController.RegDcr1] = dcr;
                var store = new MemoryEcBaselineStore();
                using var ctrl = LedController.Open(new MockBoardProvider(board), transport, store, () => 0, 240, _ => { });
                ctrl.BeginControl();
                Check.Equal(0, transport.Regs[LedController.RegGpcra1] & 0xC0, $"PWM mode for KBLT=0x{kblt:X2}");
                ctrl.EndControl();
                Check.Equal(gpcra, transport.Regs[LedController.RegGpcra1], $"mux restored for KBLT=0x{kblt:X2}");
                Check.Equal(dcr, transport.Regs[LedController.RegDcr1], $"duty restored for KBLT=0x{kblt:X2}");
            }
        });

        yield return ("controller rejects unsupported board before touching transport", () =>
        {
            var provider = new MockBoardProvider(new BoardIdentity { BoardManufacturer = "IP3", BoardProduct = "OTHER-BOARD" });
            var transport = new MockEcTransport();
            var ex = Check.Throws<EcException>(() => LedController.Open(provider, transport), "board mismatch");
            Check.Contains("Hardware tidak didukung", ex.Message, "reason");
            Check.Equal(0, transport.SelectCalls, "no slot select");
            Check.Equal(0, transport.Reads.Count, "no register reads");
            Check.Equal(0, transport.Writes.Count, "no register writes");
            Check.True(transport.Disposed, "transport disposed on failed open");
        });

        yield return ("controller rejects wrong chip with zero writes", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport { Slot0Id1 = 0x81, Slot0Id2 = 0x70 };
            var ex = Check.Throws<EcException>(() => LedController.Open(provider, transport), "unsupported chip");
            Check.Contains("tidak didukung", ex.Message, "reason");
            Check.Equal(0, transport.Writes.Count, "no writes");
            Check.True(transport.SelectCalls >= 1, "probed slot");
        });

        yield return ("controller accepts supported EC on slot 1 without writes", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport { Slot0Id1 = 0xFF, Slot0Id2 = 0xFF, Slot1Id1 = 0x55, Slot1Id2 = 0x70, Slot1Ver = 0x03 };
            using var ctrl = LedController.Open(provider, transport);
            Check.Equal(1, ctrl.Slot, "slot 1");
            Check.Equal((byte)0x55, ctrl.ChipId1, "chip id1");
            Check.Equal((byte)0x70, ctrl.ChipId2, "chip id2");
            Check.Equal((byte)0x03, ctrl.ChipRevision, "revision");
            Check.Equal(0, transport.Writes.Count, "init has no writes");
        });

        yield return ("controller rejects duty above DutyMax without clamping or writing", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            using var ctrl = LedController.Open(provider, transport, new MemoryEcBaselineStore(), () => 0, 240, _ => { });
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0xB9), "duty 0xB9");
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0xFF), "duty 0xFF");
            Check.Throws<EcException>(() => ctrl.SetDuty(0xFF), "SetDuty 0xFF");
            Check.Throws<EcException>(() => ctrl.ForceDuty(0xFF), "ForceDuty 0xFF");
            Check.Equal(0, transport.Writes.Count, "no writes on rejected duty");
        });

        yield return ("controller Begin/Duty/End writes and restores baseline", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.BeginControl();
            Check.True(ctrl.Controlling, "controlling");
            var baseline = store.TryLoad();
            Check.True(baseline != null, "baseline saved");
            Check.Equal((byte)0x40, baseline.Gpcra1, "baseline GPCRA1");
            Check.Equal((byte)0x50, baseline.Dcr1, "baseline DCR1");
            Check.Equal((byte)0x05, baseline.Kblt, "baseline KBLT");
            Check.Equal("ARN39-140H-YD", baseline.BoardProduct, "baseline board");

            ctrl.SetDutyPwm(0x5C);
            ctrl.EndControl();
            Check.False(ctrl.Controlling, "stopped controlling");
            Check.True(store.TryLoad() == null, "baseline cleared");
            Check.Equal(4, transport.Writes.Count, "write count");
            Check.Equal(((ushort)LedController.RegGpcra1, (byte)0x00), transport.Writes[0], "PWM mux enabled");
            Check.Equal(((ushort)LedController.RegDcr1, (byte)0x5C), transport.Writes[1], "duty written");
            Check.Equal(((ushort)LedController.RegDcr1, (byte)0x50), transport.Writes[2], "DCR1 restored");
            Check.Equal(((ushort)LedController.RegGpcra1, (byte)0x40), transport.Writes[3], "GPCRA1 restored");
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "final GPCRA1");
            Check.Equal((byte)0x50, transport.Regs[LedController.RegDcr1], "final DCR1");
        });

        yield return ("controller dedups identical duty and handles OFF/PWM transitions", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.BeginControl();
            Check.Equal(1, transport.Writes.Count, "only mux write");
            ctrl.SetDutyPwm(0x50);
            Check.Equal(1, transport.Writes.Count, "same duty dedup");
            ctrl.SetDutyPwm(0x5C);
            ctrl.SetDutyPwm(0x5C);
            Check.Equal(2, transport.Writes.Count, "repeat dedup");
            ctrl.SetOff();
            Check.Equal(4, transport.Writes.Count, "off writes DCR1=0 + GPCRA1 GPIO");
            Check.Equal((byte)0x00, transport.Regs[LedController.RegDcr1], "DCR1 off");
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "GPCRA1 GPIO");
            ctrl.SetDutyPwm(0x70);
            Check.Equal(6, transport.Writes.Count, "re-enter PWM + duty");
            Check.Equal((byte)0x00, transport.Regs[LedController.RegGpcra1], "PWM mode restored");
            Check.Equal((byte)0x70, transport.Regs[LedController.RegDcr1], "duty set");
            ctrl.ForceDuty(0x70);
            Check.Equal(8, transport.Writes.Count, "ForceDuty unconditionally writes");
            ctrl.EndControl();
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "restored mux");
            Check.Equal((byte)0x50, transport.Regs[LedController.RegDcr1], "restored duty");
        });

        yield return ("controller baseline recovery is idempotent and clears store", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            transport.Regs[LedController.RegGpcra1] = 0x00;
            transport.Regs[LedController.RegDcr1] = 0x80;
            var store = new MemoryEcBaselineStore();
            store.Save(new EcBaseline
            {
                BoardProduct = "ARN39-140H-YD", ChipId1 = 0x55, ChipId2 = 0x70,
                Gpcra1 = 0x40, Dcr1 = 0x33, Kblt = 0x05
            });
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.RecoverBaselineIfNeeded();
            Check.Equal(2, transport.Writes.Count, "recovery writes");
            Check.Equal(((ushort)LedController.RegDcr1, (byte)0x33), transport.Writes[0], "restore DCR1");
            Check.Equal(((ushort)LedController.RegGpcra1, (byte)0x40), transport.Writes[1], "restore GPCRA1");
            Check.True(store.TryLoad() == null, "store cleared after recovery");
            ctrl.RecoverBaselineIfNeeded();
            Check.Equal(2, transport.Writes.Count, "second recovery no-op");
        });

        yield return ("Axioo recovery refuses to write when the live state is unknown", () =>
        {
            var board = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            var transport = new MockEcTransport();
            transport.Regs[LedController.RegKblt] = 0x33;
            transport.Regs[LedController.RegDcr1] = 0x33;
            transport.Regs[LedController.RegGpcra1] = 0x00;
            var store = new MemoryEcBaselineStore();
            store.Save(new EcBaseline
            {
                BoardProduct = "Mybook Hype 5 AMD X6", ChipId1 = 0x55, ChipId2 = 0x70,
                Gpcra1 = 0x40, Dcr1 = 0xB8, Kblt = 0x00
            });
            using var ctrl = LedController.Open(new MockBoardProvider(board), transport, store, () => 0, 240, _ => { });
            var ex = Check.Throws<EcException>(() => ctrl.RecoverBaselineIfNeeded(), "unknown state during recovery");
            Check.Contains("Fn+F9", ex.Message, "actionable message");
            Check.Equal(0, transport.Writes.Count, "no writes on unknown recovery state");
            Check.True(store.TryLoad() != null, "baseline retained after refused recovery");
        });

        yield return ("Axioo recovery writes baseline when the live state matches a known Fn+F9 pattern", () =>
        {
            var board = new BoardIdentity
            {
                BoardManufacturer = "Axioo",
                BoardProduct = "Mybook Hype 5 AMD X6",
                SystemManufacturer = "Axioo",
                SystemProduct = "Mybook Hype 5 AMD X6",
                SystemSku = "2430N"
            };
            var transport = new MockEcTransport();
            transport.Regs[LedController.RegKblt] = 0x5C;
            transport.Regs[LedController.RegDcr1] = 0x5C;
            transport.Regs[LedController.RegGpcra1] = 0x00;
            var store = new MemoryEcBaselineStore();
            store.Save(new EcBaseline
            {
                BoardProduct = "Mybook Hype 5 AMD X6", ChipId1 = 0x55, ChipId2 = 0x70,
                Gpcra1 = 0x40, Dcr1 = 0xB8, Kblt = 0x00
            });
            using var ctrl = LedController.Open(new MockBoardProvider(board), transport, store, () => 0, 240, _ => { });
            ctrl.RecoverBaselineIfNeeded();
            Check.Equal(2, transport.Writes.Count, "recovery writes on known state");
            Check.Equal(((ushort)LedController.RegDcr1, (byte)0xB8), transport.Writes[0], "restore DCR1");
            Check.Equal(((ushort)LedController.RegGpcra1, (byte)0x40), transport.Writes[1], "restore GPCRA1");
            Check.True(store.TryLoad() == null, "store cleared after recovery");
        });

        yield return ("controller rejects mismatched or corrupt baseline before writes", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            store.Save(new EcBaseline
            {
                BoardProduct = "OTHER", ChipId1 = 0x55, ChipId2 = 0x70,
                Gpcra1 = 0x40, Dcr1 = 0x33, Kblt = 0x05
            });
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            Check.Throws<EcException>(() => ctrl.RecoverBaselineIfNeeded(), "baseline mismatch");
            Check.Equal(0, transport.Writes.Count, "no writes on mismatch");
            Check.True(store.TryLoad() != null, "mismatched baseline retained for inspection");

            var temp = TestPaths.NewTempDir("baseline");
            try
            {
                string path = Path.Combine(temp, "ec-baseline.json");
                File.WriteAllText(path, "{not valid json");
                var fileStore = new FileEcBaselineStore(path);
                Check.Throws<EcException>(() => fileStore.TryLoad(), "corrupt baseline file");
            }
            finally { TestPaths.TryDelete(temp); }
        });

        yield return ("controller retains baseline and blocks writes when recovery fails", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport { FailAtWriteNumber = 1 };
            var store = new MemoryEcBaselineStore();
            store.Save(new EcBaseline
            {
                BoardProduct = "ARN39-140H-YD", ChipId1 = 0x55, ChipId2 = 0x70,
                Gpcra1 = 0x40, Dcr1 = 0x33, Kblt = 0x05
            });
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            Check.Throws<EcException>(() => ctrl.RecoverBaselineIfNeeded(), "first recovery fails");
            Check.True(store.TryLoad() != null, "baseline kept");
            int writesBefore = transport.Writes.Count;
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0x10), "pending recovery blocks operations");
            Check.Equal(writesBefore, transport.Writes.Count, "no writes while pending");

            transport.FailAtWriteNumber = -1;
            ctrl.RecoverBaselineIfNeeded();
            Check.True(store.TryLoad() == null, "baseline cleared after retry");
            ctrl.SetDutyPwm(0x10);
            Check.True(ctrl.Controlling, "control works after recovery");
        });

        yield return ("controller EndControl failure keeps baseline and pending recovery blocks writes", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.BeginControl();
            ctrl.SetDutyPwm(0x5C);
            transport.FailWriteAddrOnce = LedController.RegGpcra1;
            Check.Throws<EcException>(() => ctrl.EndControl(), "restore GPCRA1 fails");
            Check.False(ctrl.Controlling, "control released");
            Check.True(store.TryLoad() != null, "baseline retained");
            int writesBefore = transport.Writes.Count;
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0x20), "pending recovery blocks new control");
            Check.Equal(writesBefore, transport.Writes.Count, "no new writes");
            ctrl.RecoverBaselineIfNeeded();
            Check.True(store.TryLoad() == null, "recovered baseline cleared");
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "mux restored");
            Check.Equal((byte)0x50, transport.Regs[LedController.RegDcr1], "duty restored");
        });

        yield return ("controller rejects stale/mismatched board identity mid-session without writes", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.BeginControl();
            int writesBefore = transport.Writes.Count;
            provider.Board = new BoardIdentity { BoardManufacturer = "IP3", BoardProduct = "TAMPERED" };
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0x5C), "stale board rejected");
            Check.Equal(writesBefore, transport.Writes.Count, "no write on stale identity");
            Check.Throws<EcException>(() => ctrl.EndControl(), "no restore write with invalid identity");
            Check.Equal(writesBefore, transport.Writes.Count, "EndControl did not write unverified");
            Check.True(store.TryLoad() != null, "baseline retained");
        });

        yield return ("controller rejects provider error mid-session without writes", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.BeginControl();
            int writesBefore = transport.Writes.Count;
            provider.Error = new IOException("registry unavailable");
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0x5C), "provider error rejected");
            Check.Equal(writesBefore, transport.Writes.Count, "no write on provider error");
        });

        yield return ("controller rate-limits writes but still allows restore", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            long now = 1000;
            using var ctrl = LedController.Open(provider, transport, store, () => now, 1, _ => { });
            ctrl.BeginControl();
            ctrl.SetDutyPwm(0x10);
            Check.Throws<EcException>(() => ctrl.SetDutyPwm(0x20), "second write in same second rejected");
            Check.False(transport.Writes.Any(w => w.addr == LedController.RegDcr1 && w.value == 0x20), "rejected write absent");
            now += 1000;
            ctrl.SetDutyPwm(0x20);
            Check.True(transport.Writes.Any(w => w.addr == LedController.RegDcr1 && w.value == 0x20), "allowed after window");
            now += 0;
            Check.Throws<EcException>(() => ctrl.ForceDuty(0x30), "force rate limited");
            ctrl.EndControl();
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "restore still works");
            Check.Equal((byte)0x50, transport.Regs[LedController.RegDcr1], "restore still works");
            Check.True(store.TryLoad() == null, "baseline cleared after restore");
        });

        yield return ("controller test pattern restores state and logs", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            var logs = new List<string>();
            ctrl.RunTestPattern(logs.Add);
            Check.True(ctrl.Controlling, "test keeps control session");
            Check.True(logs.Any(l => l.Contains("Dipulihkan")), "restore log");
            Check.True(transport.Writes.Count >= 4, "pattern writes occurred");
            var lastTwo = transport.Writes.Skip(transport.Writes.Count - 2).ToArray();
            Check.Equal(((ushort)LedController.RegDcr1, (byte)0x50), lastTwo[0], "pattern restored DCR1");
            Check.Equal(((ushort)LedController.RegGpcra1, (byte)0x00), lastTwo[1], "pattern restored pre-pattern GPCRA1");
            ctrl.EndControl();
            Check.True(store.TryLoad() == null, "baseline cleared");
        });

        yield return ("controller test pattern restores even when a pattern write fails", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport { FailAtWriteNumber = 3 };
            var store = new MemoryEcBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            var logs = new List<string>();
            var ex = Check.Throws<EcException>(() => ctrl.RunTestPattern(logs.Add), "pattern write failure");
            Check.Contains("Tes lampu gagal", ex.Message, "error message");
            var lastTwo = transport.Writes.Skip(transport.Writes.Count - 2).ToArray();
            Check.Equal(((ushort)LedController.RegDcr1, (byte)0x50), lastTwo[0], "restore DCR1 attempted");
            Check.Equal(((ushort)LedController.RegGpcra1, (byte)0x00), lastTwo[1], "restore GPCRA1 attempted");
            Check.True(store.TryLoad() != null, "baseline retained until EndControl");
            ctrl.EndControl();
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "original baseline restored");
        });

        yield return ("controller Dispose restores baseline and disposes transport", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new MemoryEcBaselineStore();
            var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            ctrl.BeginControl();
            ctrl.SetDutyPwm(0x5C);
            ctrl.Dispose();
            Check.Equal((byte)0x40, transport.Regs[LedController.RegGpcra1], "restored on dispose");
            Check.Equal((byte)0x50, transport.Regs[LedController.RegDcr1], "restored duty on dispose");
            Check.True(store.TryLoad() == null, "baseline cleared on dispose");
            Check.True(transport.Disposed, "transport disposed");
        });

        yield return ("controller refuses BeginControl if baseline save fails before any write", () =>
        {
            var provider = new MockBoardProvider();
            var transport = new MockEcTransport();
            var store = new ThrowingBaselineStore();
            using var ctrl = LedController.Open(provider, transport, store, () => 0, 240, _ => { });
            Check.Throws<EcException>(() => ctrl.BeginControl(), "store save failure");
            Check.Equal(0, transport.Writes.Count, "no writes when baseline cannot be persisted");
            Check.False(ctrl.Controlling, "not controlling");
        });

        yield return ("file baseline store saves, loads, clears atomically under D:\\Codex", () =>
        {
            string dir = TestPaths.NewTempDir("filestore");
            try
            {
                string path = Path.Combine(dir, "ec-baseline.json");
                var store = new FileEcBaselineStore(path);
                Check.True(store.TryLoad() == null, "missing returns null");
                var b = new EcBaseline
                {
                    BoardProduct = "ARN39-140H-YD", ChipId1 = 0x55, ChipId2 = 0x70,
                    Gpcra1 = 0x40, Dcr1 = 0x50, Kblt = 0x05
                };
                store.Save(b);
                Check.True(File.Exists(path), "file written");
                Check.False(Directory.EnumerateFiles(dir, "*.tmp.*").Any(), "temp cleaned");
                var loaded = store.TryLoad();
                Check.Equal(b.Gpcra1, loaded.Gpcra1, "loaded GPCRA1");
                Check.Equal(b.Dcr1, loaded.Dcr1, "loaded DCR1");
                Check.Equal(b.BoardProduct, loaded.BoardProduct, "loaded board");
                store.Clear();
                Check.False(File.Exists(path), "cleared");
            }
            finally { TestPaths.TryDelete(dir); }
        });
    }

    private sealed class ThrowingBaselineStore : IEcBaselineStore
    {
        public EcBaseline TryLoad() => null;
        public void Save(EcBaseline baseline) => throw new IOException("disk full");
        public void Clear() { }
    }
}
