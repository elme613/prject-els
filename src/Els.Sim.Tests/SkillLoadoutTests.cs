namespace Els.Sim.Tests;

public class SkillLoadoutTests
{
    [Fact]
    public void Default_IsIdentity()
    {
        Assert.Equal([0, 1, 2, 3], Enumerable.Range(0, SkillTable.SlotCount).Select(slot => SkillLoadout.Default[slot]));
        var table = SkillLoadout.Default.ApplyTo(SkillTable.Bow);
        Assert.Equal(
            Enumerable.Range(0, SkillTable.SlotCount).Select(slot => SkillTable.Bow[slot]!.MoveId),
            Enumerable.Range(0, SkillTable.SlotCount).Select(slot => table[slot]!.MoveId));
    }

    [Fact]
    public void WithSlot_SwapsWithTheSlotHoldingThatSkill()
    {
        var loadout = SkillLoadout.Default.WithSlot(0, 3);
        Assert.Equal([3, 1, 2, 0], Enumerable.Range(0, SkillTable.SlotCount).Select(slot => loadout[slot]));

        // 同じ枠に同じスキルを入れ直しても変わらない。
        Assert.Equal(loadout, loadout.WithSlot(0, 3));
    }

    [Fact]
    public void FromPacked_RejectsDuplicatesAndGarbage()
    {
        Assert.Equal(SkillLoadout.Default, SkillLoadout.FromPacked(0));
        Assert.Equal(SkillLoadout.Default, SkillLoadout.FromPacked(-1));
        Assert.Equal(SkillLoadout.Default, SkillLoadout.FromPacked(255));

        var loadout = SkillLoadout.Default.WithSlot(1, 2).WithSlot(0, 3);
        Assert.Equal(loadout, SkillLoadout.FromPacked(loadout.Packed));
    }

    [Fact]
    public void Rearranged_MovesCostCooldownAndSlotWithTheSkill()
    {
        var loadout = SkillLoadout.Default.WithSlot(0, 3);
        var table = loadout.ApplyTo(SkillTable.Staff);

        Assert.Equal(MoveId.StaffSkillGigaFlare, table[0]!.MoveId);
        Assert.Equal(0, table[0]!.Slot);
        Assert.Equal(SkillTable.Staff[3]!.MpCost, table[0]!.MpCost);
        Assert.Equal(SkillTable.Staff[3]!.CooldownTicks, table[0]!.CooldownTicks);
        Assert.Equal(MoveId.StaffSkillTeleport, table[3]!.MoveId);
        Assert.Equal(3, table[3]!.Slot);
        Assert.Equal(table[0], table.Find(MoveId.StaffSkillGigaFlare));
    }

    [Fact]
    public void WithSlot_ReplacesWithUnequippedPoolSkill()
    {
        var loadout = SkillLoadout.Default.WithSlot(0, 7);
        Assert.Equal([7, 1, 2, 3], Enumerable.Range(0, SkillTable.SlotCount).Select(slot => loadout[slot]));
        Assert.Equal(loadout, SkillLoadout.FromPacked(loadout.Packed));

        var table = loadout.ApplyTo(SkillTable.Default);
        Assert.Equal(MoveId.SkillArmageddonBlade, table[0]!.MoveId);
        Assert.Equal(8, SkillTable.Default.Pool.Count);
    }

    [Fact]
    public void Rearranged_LeavesTablesWithEmptySlotsAlone()
    {
        Assert.Same(SkillTable.Empty, SkillTable.Empty.Rearranged(SkillLoadout.Default.WithSlot(0, 3)));
        Assert.Same(SkillTable.Boss, SkillTable.Boss.Rearranged(SkillLoadout.Default.WithSlot(0, 3)));
    }
}
