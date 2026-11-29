package matching

import (
	"math"
	"sort"
	"strings"
)

// InvestorWeights are the weights of the A-06 investor score. They must sum to 1.
//
// The README formula is S = 100 * (w1*Sector + w2*Stage + w3*TicketFit + w4*Geography). A-06 has no
// amount the founder wants to raise, so TicketFit is not computed yet and its weight is 0; B-03 adds it
// (and reads the weights from configuration).
type InvestorWeights struct {
	Sector    float64 `json:"sector"`
	Stage     float64 `json:"stage"`
	Geography float64 `json:"geography"`
}

// DefaultInvestorWeights is the simple A-06 rule: sector first, then stage, then geography.
var DefaultInvestorWeights = InvestorWeights{Sector: 0.5, Stage: 0.3, Geography: 0.2}

// InvestorFactors explains a score: every factor is in [0, 1].
type InvestorFactors struct {
	Sector    float64 `json:"sector"`    // 1 if the founder's sector is one of the investor's sectors
	Stage     float64 `json:"stage"`     // 1 if the founder's stage is one of the investor's stages
	Geography float64 `json:"geography"` // 1 if the founder's city is one of the investor's geographies
}

// InvestorMatch is one ranked investor for a founder.
type InvestorMatch struct {
	Investor Profile
	Score    float64 // 0 to 100, rounded to 2 decimals
	Factors  InvestorFactors
}

// InvestorFactorsFor computes the factors of investor for founder. Missing values or empty lists
// give 0 for that factor (README: guard against empty sets).
func InvestorFactorsFor(founder, investor Profile) InvestorFactors {
	return InvestorFactors{
		Sector:    indicator(containsFold(investor.Sectors, founder.Sector)),
		Stage:     indicator(containsFold(investor.Stages, founder.Stage)),
		Geography: indicator(containsFold(investor.Geographies, founder.City)),
	}
}

// Score is 100 times the weighted sum of the factors, rounded to 2 decimals.
func (w InvestorWeights) Score(f InvestorFactors) float64 {
	s := 100 * (w.Sector*f.Sector + w.Stage*f.Stage + w.Geography*f.Geography)
	return math.Round(s*100) / 100
}

// RankInvestors scores every profile with role Investor (other roles and the founder are skipped) and
// sorts by score (high first), then completeness (high first), then display name and user id, so the
// order is deterministic.
func RankInvestors(founder Profile, candidates []Profile, w InvestorWeights) []InvestorMatch {
	matches := make([]InvestorMatch, 0, len(candidates))
	for _, c := range candidates {
		if c.Role != RoleInvestor || c.UserID == founder.UserID {
			continue
		}
		f := InvestorFactorsFor(founder, c)
		matches = append(matches, InvestorMatch{Investor: c, Score: w.Score(f), Factors: f})
	}
	sort.SliceStable(matches, func(i, j int) bool {
		a, b := matches[i], matches[j]
		if a.Score != b.Score {
			return a.Score > b.Score
		}
		if a.Investor.Completeness != b.Investor.Completeness {
			return a.Investor.Completeness > b.Investor.Completeness
		}
		if na, nb := strings.ToLower(a.Investor.DisplayName), strings.ToLower(b.Investor.DisplayName); na != nb {
			return na < nb
		}
		return a.Investor.UserID.String() < b.Investor.UserID.String()
	})
	return matches
}

func indicator(ok bool) float64 {
	if ok {
		return 1
	}
	return 0
}
