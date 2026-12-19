namespace RobinHood70.HoodBot.Jobs.JobModels;

using System;

internal sealed class EsoSkillInputValues(int defaultArmor, int defaultDamage, int defaultHealth, int defaultLevel, int defaultMagStam)
{
	#region Static Properties
	public static EsoSkillInputValues SkillBrowserDefault { get; } = new EsoSkillInputValues(11000, 2000, 20000, 66, 20000);

	public static EsoSkillInputValues WikiDefault { get; } = new EsoSkillInputValues(10000, 3000, 16000, 66, 30000);
	#endregion

	#region Public Properties
	public int AnimalCompanionSkills { get; }

	public int ArmorTypes =>
		(this.HeavyArmorPieces.HasValue ? 1 : 0) +
		(this.MediumArmorPieces.HasValue ? 1 : 0) +
		(this.LightArmorPieces.HasValue ? 1 : 0);

	public int AssassinSkills { get; }

	public int BoneTyrantSkills { get; }

	public object[] ChannelDamageDone { get; } = [];

	public int? DaggerWeapon { get; } = 0;

	public object[] Damage { get; } = [];

	public int DamageShield { get; }

	public object[] DotDamageDone { get; } = [];

	public int DraconicPowerSkills { get; }

	public int EffectiveLevel { get; } = defaultLevel;

	public int FightersGuildSkills { get; }

	public int GraveLordSkills { get; }

	public int GreenBalanceSkills { get; }

	public object[] Healing { get; } = [new object[] { "Done", 0 }];

	public int Health { get; } = defaultHealth;

	public int? HeavyArmorPieces { get; }

	public int HeraldoftheTomeSkills { get; }

	public int? LightArmorPieces { get; }

	public int MagesGuildSkills { get; }

	public int Magicka { get; } = defaultMagStam;

	public int MaxDamage => Math.Max(this.SpellDamage, this.WeaponDamage);

	public int MaxStat => Math.Max(this.Magicka, this.Stamina);

	public int? MediumArmorPieces { get; }

	public int PhysicalResist { get; } = defaultArmor;

	public int ShadowSkills { get; }

	public int SiphoningSkills { get; }

	public object[] SkillDamage { get; } = [];

	public object[] SkillHealing { get; } = [];

	public object[] SkillSpellDamage { get; } = [];

	public int SoldierofApocryphaSkills { get; }

	public int SorcererSkills { get; }

	public int SpellDamage { get; } = defaultDamage;

	public int SpellResist { get; } = defaultArmor;

	public int Stamina { get; } = defaultMagStam;

	public int SupportSkills { get; }

	public int WeaponDamage { get; } = defaultDamage;

	public int WeaponPower { get; }

	public int WintersEmbraceSkills { get; }
	#endregion
}