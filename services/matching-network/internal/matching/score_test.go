package matching

import (
	"math"
	"testing"

	"github.com/google/uuid"
)

func ptr[T any](v T) *T { return &v }

func founder() Profile {
	return Profile{UserID: uuid.New(), Role: RoleFounder, DisplayName: "Asha",
		Sector: ptr("AgriTech"), Stage: ptr("mvp"), City: ptr("Rohtak")}
}

func investor(name string, sectors, stages, geos []string, completeness int) Profile {
	return Profile{UserID: uuid.New(), Role: RoleInvestor, DisplayName: name,
		Sectors: sectors, Stages: stages, Geographies: geos, Completeness: completeness}
}

func TestDefaultWeightsSumToOne(t *testing.T) {
	w := DefaultInvestorWeights
	if s := w.Sector + w.Stage + w.Geography; math.Abs(s-1) > 1e-9 {
		t.Fatalf("weights sum to %v", s)
	}
}

func TestInvestorFactors(t *testing.T) {
	f := founder()
	cases := []struct {
		name  string
		inv   Profile
		want  InvestorFactors
		score float64
	}{
		{"all match, case and spaces ignored",
			investor("A", []string{" agritech "}, []string{"MVP", "seed"}, []string{"ROHTAK"}, 100),
			InvestorFactors{1, 1, 1}, 100},
		{"sector only", investor("B", []string{"AgriTech"}, []string{"seed"}, []string{"Delhi"}, 100),
			InvestorFactors{1, 0, 0}, 50},
		{"stage and geography", investor("C", []string{"FinTech"}, []string{"mvp"}, []string{"Rohtak"}, 100),
			InvestorFactors{0, 1, 1}, 50},
		{"empty sets give 0", investor("D", []string{}, nil, []string{}, 0),
			InvestorFactors{0, 0, 0}, 0},
		{"geography only", investor("E", nil, nil, []string{"rohtak"}, 0),
			InvestorFactors{0, 0, 1}, 20},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got := InvestorFactorsFor(f, tc.inv)
			if got != tc.want {
				t.Fatalf("factors %+v, want %+v", got, tc.want)
			}
			if s := DefaultInvestorWeights.Score(got); s != tc.score {
				t.Fatalf("score %v, want %v", s, tc.score)
			}
		})
	}
}

func TestFounderWithoutValuesScoresZero(t *testing.T) {
	empty := Profile{UserID: uuid.New(), Role: RoleFounder, DisplayName: "X", Sector: ptr("  ")}
	inv := investor("A", []string{""}, []string{""}, []string{""}, 100)
	if f := InvestorFactorsFor(empty, inv); f != (InvestorFactors{}) {
		t.Fatalf("blank values must not match: %+v", f)
	}
}

func TestScoreRounding(t *testing.T) {
	w := InvestorWeights{Sector: 1.0 / 3, Stage: 1.0 / 3, Geography: 1.0 / 3}
	if s := w.Score(InvestorFactors{Sector: 1}); s != 33.33 {
		t.Fatalf("score %v, want 33.33", s)
	}
}

func TestRankInvestorsOrderAndFiltering(t *testing.T) {
	f := founder()
	full := investor("Zed Capital", []string{"agritech"}, []string{"mvp"}, []string{"rohtak"}, 50)
	sectorHigh := investor("beta", []string{"agritech"}, nil, nil, 90)
	sectorLow := investor("Alpha", []string{"agritech"}, nil, nil, 40)
	sectorLowB := investor("alpha", []string{"agritech"}, nil, nil, 40) // same name, order by id
	none := investor("Nobody", nil, nil, nil, 100)
	otherFounder := Profile{UserID: uuid.New(), Role: RoleFounder, DisplayName: "F", Sectors: []string{"agritech"}}
	self := f
	self.Role = RoleInvestor // even if the projection were odd, never match the caller

	ranked := RankInvestors(f, []Profile{none, sectorLow, otherFounder, full, sectorLowB, sectorHigh, self}, DefaultInvestorWeights)
	if len(ranked) != 5 {
		t.Fatalf("want 5 investors, got %d", len(ranked))
	}
	wantFirst := []Profile{full, sectorHigh}
	for i, w := range wantFirst {
		if ranked[i].Investor.UserID != w.UserID {
			t.Fatalf("position %d is %s, want %s", i, ranked[i].Investor.DisplayName, w.DisplayName)
		}
	}
	a, b := ranked[2].Investor, ranked[3].Investor
	if a.Completeness != 40 || b.Completeness != 40 || a.UserID.String() > b.UserID.String() {
		t.Fatalf("ties must be broken by name then id: %v %v", a, b)
	}
	if ranked[4].Investor.UserID != none.UserID || ranked[4].Score != 0 {
		t.Fatalf("last should be the non-matching investor")
	}
	if ranked[0].Score != 100 || ranked[1].Score != 50 {
		t.Fatalf("scores %v %v", ranked[0].Score, ranked[1].Score)
	}
}
